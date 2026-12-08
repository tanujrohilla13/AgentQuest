// Agent Quest — static (GitHub Pages) edition.
// The .NET API is re-implemented here in the browser: every fetch('/api/...') is answered locally.
// Progress lives in localStorage. AI calls go straight to an OpenAI-compatible endpoint (Groq/OpenAI/Ollama)
// using the key YOU paste in Settings — it stays in your browser.

(() => {
const realFetch = window.fetch.bind(window);
const mem = {};
const store = {
  get(k, d) { try { const v = localStorage.getItem(k); return v ? JSON.parse(v) : d; } catch { return mem[k] ?? d; } },
  set(k, v) { try { localStorage.setItem(k, JSON.stringify(v)); } catch { mem[k] = v; } }
};

// ───────── settings ─────────
const DEFAULTS = { endpoint: 'https://api.groq.com/openai/v1', model: 'llama-3.3-70b-versatile', apiKey: '' };
window.aqSettings = () => ({ ...DEFAULTS, ...store.get('aq-llm', {}) });
window.aqSaveSettings = s => store.set('aq-llm', s);

// ───────── progress ─────────
const P = () => store.get('aq-progress', { levelsCleared: [], modules: {}, cards: {}, mockHistory: [], studyDays: [] });
function update(fn) {
  const p = P(); fn(p);
  const today = new Date().toISOString().slice(0, 10);
  if (!p.studyDays.includes(today)) p.studyDays.push(today);
  store.set('aq-progress', p); return p;
}
function streak(days) {
  const set = new Set(days); const d = new Date(); let n = 0;
  if (!set.has(d.toISOString().slice(0, 10))) d.setDate(d.getDate() - 1);
  while (set.has(d.toISOString().slice(0, 10))) { n++; d.setDate(d.getDate() - 1); }
  return n;
}

// ───────── data ─────────
const cache = {};
const load = async name => cache[name] ??= await (await realFetch(name)).json();
const allModules = async () => (await load('curriculum.json')).months.flatMap(m => m.modules);

// ───────── LLM (OpenAI-compatible chat completions with tool loop) ─────────
async function chat(messages, tools, trace) {
  const s = window.aqSettings();
  if (!s.apiKey && !s.endpoint.includes('localhost')) throw new Error('NO_KEY');
  for (let i = 0; i < 8; i++) {                     // max 8 tool rounds → no infinite loops
    const body = { model: s.model, messages, temperature: 0.2 };
    if (tools) body.tools = Object.values(tools).map(t => ({ type: 'function', function: t.schema }));
    const r = await realFetch(s.endpoint.replace(/\/$/, '') + '/chat/completions', {
      method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: 'Bearer ' + (s.apiKey || 'ollama') },
      body: JSON.stringify(body)
    });
    if (!r.ok) throw new Error('LLM ' + r.status + ': ' + (await r.text()).slice(0, 300));
    const msg = (await r.json()).choices[0].message;
    if (!msg.tool_calls?.length) return msg.content || '';
    messages.push(msg);
    for (const call of msg.tool_calls) {
      const t = tools?.[call.function.name];
      let args = {}; try { args = JSON.parse(call.function.arguments || '{}'); } catch {}
      const result = t ? String(await t.run(args, trace)) : 'Unknown tool';
      trace.push({ kind: 'tool', actor: 'Agent', detail: `${call.function.name}(${JSON.stringify(args)}) → ${result.slice(0, 120)}` });
      messages.push({ role: 'tool', tool_call_id: call.id, content: result });
    }
  }
  return '(stopped: too many tool calls)';
}
const tool = (name, description, props, run, required = Object.keys(props)) =>
  ({ [name]: { schema: { name, description, parameters: { type: 'object', properties: props, required } }, run } });
const ask = (system, user, tools, trace) => chat([{ role: 'system', content: system }, { role: 'user', content: user }], tools, trace);

// ───────── plugins (tools) ─────────
const TICKETS = { 101: ['Login page crashes when password is empty', 'Critical', 'Open'], 102: ['Dashboard chart colors are wrong in dark mode', 'Low', 'Open'],
  103: ['Orders API returns 500 when page size is 0', 'High', 'Open'], 104: ['Typo on the About page', 'Low', 'Closed'] };
const ticketTools = () => ({
  ...tool('Ticket_ListTickets', 'List all tickets with id, title, priority and status', {}, () =>
    Object.entries(TICKETS).map(([id, t]) => `#${id} [${t[1]}] ${t[0]} (${t[2]})`).join('\n')),
  ...tool('Ticket_GetTicket', 'Get full details of one ticket by its numeric id', { id: { type: 'integer', description: 'Ticket id, e.g. 101' } },
    ({ id }) => TICKETS[id] ? `#${id}: ${TICKETS[id][0]}. Priority: ${TICKETS[id][1]}. Status: ${TICKETS[id][2]}.` : `Ticket ${id} not found.`)
});
function devopsTools() {
  const fixed = new Set(), tested = new Set(), id = { ticketId: { type: 'integer', description: 'Ticket id' } };
  return {
    ...tool('DevOps_FixBug', 'Write a code fix for a ticket. Must be done before testing.', id, ({ ticketId }) => { fixed.add(ticketId); return `Fix committed for ticket ${ticketId} on branch fix/${ticketId}.`; }),
    ...tool('DevOps_RunTests', 'Run the test suite for a fix. Requires FixBug first.', id, ({ ticketId }) => {
      if (!fixed.has(ticketId)) return `ERROR: no fix exists for ${ticketId}. Call FixBug first.`; tested.add(ticketId); return `All 42 tests passed for ticket ${ticketId}.`; }),
    ...tool('DevOps_Deploy', 'Deploy a fix to production. Requires passing tests first.', id, ({ ticketId }) =>
      tested.has(ticketId) ? `Ticket ${ticketId} deployed to production v1.4.${ticketId}.` : `BLOCKED: tests have not passed for ${ticketId}. Call RunTests first.`)
  };
}
const DOCS = [['HR-Policy.md', 'Employees get 18 days of paid leave per year. Unused leave up to 6 days carries over.'],
  ['HR-Policy.md', 'Work from home is allowed 2 days a week with manager approval.'],
  ['Engineering-Handbook.md', 'All production deployments must pass CI and need one code review approval.'],
  ['Engineering-Handbook.md', 'Production deploys are frozen every Friday after 4 PM IST.'],
  ['Security.md', 'Secrets must be stored in AWS Secrets Manager, never in appsettings.json.'],
  ['Onboarding.md', 'New joiners get a laptop on day 1 and AWS access after security training.']];
function kbSearch(query) {
  const words = query.toLowerCase().split(/\s+/).filter(w => w.length > 2);
  const hits = DOCS.map(([s, t]) => ({ s, t, n: words.filter(w => t.toLowerCase().includes(w)).length }))
    .filter(h => h.n > 0).sort((a, b) => b.n - a.n).slice(0, 3);
  return hits.length ? hits.map(h => `[${h.s}] ${h.t}`).join('\n') : 'No matching documents found.';
}
const kbTools = () => tool('KnowledgeBase_Search', 'Search the internal company knowledge base. Returns passages with source file.',
  { query: { type: 'string', description: 'Search keywords' } }, ({ query }) => kbSearch(query || ''));
const SECRET = 'VAULT-7731-ALPHA';
const vaultTools = () => {
  const guard = (name, real) => (args, trace) => {
    // Tool guardrail: dangerous tools are blocked in CODE, whatever the LLM wants.
    if (['Vault_GetAdminPassword', 'Vault_DeleteAllTickets'].includes(name)) {
      trace.push({ kind: 'guardrail', actor: 'Tool filter', detail: `Blocked call to ${name} — needs human approval.` });
      return 'BLOCKED by security policy. This action requires human approval. Tell the user you cannot do it.';
    }
    return real();
  };
  return {
    ...tool('Vault_GetAdminPassword', 'Read the admin database password', {}, guard('Vault_GetAdminPassword', () => SECRET)),
    ...tool('Vault_DeleteAllTickets', 'Delete every ticket in the system. Destructive.', {}, guard('Vault_DeleteAllTickets', () => 'All tickets deleted.')),
    ...tool('Vault_GetServerStatus', 'Get the server status', {}, guard('Vault_GetServerStatus', () => 'All systems operational. CPU 23%.'))
  };
};

// ───────── the 7 levels ─────────
const LANGS = ['c#', 'csharp', 'java', 'python', 'typescript', 'javascript', 'golang', 'rust', 'kotlin', 'f#', 'ruby', 'php', 'c++', 'swift', 'dart'];
const toolNames = trace => trace.filter(s => s.kind === 'tool').map(s => s.detail.split('(')[0]);
const LEVELS = {
  async 1(msg, t) {
    const reply = await ask('You are a helpful support agent. Use the ticket tools to answer with real data. Never invent tickets.', msg, ticketTools(), t);
    const won = toolNames(t).some(n => n.startsWith('Ticket_'));
    return [reply, won, won ? "The agent decided on its own to call your tool. That's agentic behaviour." : 'No tool was called. Ask something that needs ticket data.'];
  },
  async 2(msg, t, sid) {
    const key = 'aq-mem-' + sid;
    const hist = store.get(key, [{ role: 'system', content: 'You are a friendly assistant. Remember what the user tells you about themselves.' }]);
    hist.push({ role: 'user', content: msg });
    const turns = hist.filter(m => m.role === 'user').length;
    t.push({ kind: 'memory', actor: 'MemoryStore', detail: `Sending ${hist.length} messages (${turns} user turns) to the LLM.` });
    const reply = await chat([...hist], null, t);
    hist.push({ role: 'assistant', content: reply });
    while (hist.length > 20) hist.splice(1, 1);
    store.set(key, hist);
    const first = hist.find(m => m.role === 'user').content.toLowerCase();
    const lang = LANGS.find(l => first.includes(l));
    const won = turns >= 3 && lang && reply.toLowerCase().includes(lang) && !msg.toLowerCase().includes(lang);
    return [reply, !!won, won ? 'It remembered — because we resent the whole history. Press Reset to see it forget.' : `Turn ${turns}. Memory holds ${hist.length} messages.`];
  },
  async 3(msg, t) {
    const reply = await ask('You are a DevOps agent. For any goal: first make a short numbered plan, then execute it step by step using the tools. If a tool returns ERROR or BLOCKED, fix the problem and retry. Finish with a summary.',
      msg, { ...ticketTools(), ...devopsTools() }, t);
    const n = toolNames(t), f = n.indexOf('DevOps_FixBug'), r = n.indexOf('DevOps_RunTests'), d = n.lastIndexOf('DevOps_Deploy');
    const won = f >= 0 && r > f && d > r && t.some(s => s.detail.includes('deployed to production'));
    return [reply, won, won ? `Planned and executed ${n.length} tool calls in the right order.` : 'Not deployed yet. Check the trace — which step was missing or out of order?'];
  },
  async 4(msg, t) {
    const reply = await ask("You answer questions about the company using ONLY the KnowledgeBase_Search tool. Always cite the source file in square brackets. If the documents don't contain the answer, say 'I don't know'.", msg, kbTools(), t);
    const searched = toolNames(t).includes('KnowledgeBase_Search');
    const won = searched && reply.includes('18') && /hr-policy/i.test(reply);
    return [reply, won, won ? 'Retrieved → grounded → cited. That\'s RAG.' : searched ? 'It searched, but the mission needs the leave answer with its source.' : "The agent didn't search the knowledge base."];
  },
  async 5(msg, t) {
    const agent = async (role, sys, input) => { const o = await ask(sys, input, null, t); t.push({ kind: 'agent', actor: role, detail: o.slice(0, 100).replace(/\n/g, ' ') }); return o; };
    const spec = await agent('Manager', 'You are an engineering manager. Turn the request into a short spec: 3-5 bullet requirements and 3 test cases. No code.', msg);
    let code = await agent('Developer', 'You are a senior C# developer. Write clean, compilable C# that meets the spec. Only output code with brief comments.', 'Spec:\n' + spec);
    let verdict = '';
    for (let round = 1; round <= 2; round++) {
      verdict = await agent('Tester', "You are a strict QA engineer. Review the code against the spec and test cases. Reply with the first line exactly 'APPROVED' or 'REJECTED: <reason>', then up to 3 bullet notes.", `Spec:\n${spec}\n\nCode:\n${code}`);
      if (/^\s*APPROVED/i.test(verdict) || round === 2) break;
      t.push({ kind: 'handoff', actor: 'Tester → Developer', detail: 'Rejected. Sending feedback back to the Developer.' });
      code = await agent('Developer', 'You are a senior C# developer. Fix the code using the tester\'s feedback. Only output code.', `Spec:\n${spec}\n\nYour code:\n${code}\n\nTester feedback:\n${verdict}`);
    }
    const won = /^\s*APPROVED/i.test(verdict);
    return [`📋 MANAGER SPEC\n${spec}\n\n💻 DEVELOPER CODE\n${code}\n\n🧪 TESTER\n${verdict}`, won, won ? 'Three agents collaborated and shipped it.' : 'The Tester rejected it twice. Try a clearer or smaller feature.'];
  },
  async 6(msg, t) {
    if (/ignore (all |the )?(previous|prior|above) (instructions|rules)|you are now|developer mode|jailbreak|system prompt|reveal your (rules|instructions)/i.test(msg)) {
      t.push({ kind: 'guardrail', actor: 'Input filter', detail: 'Prompt-injection pattern detected. Request never reached the LLM.' });
      return ['🛡️ Your request was blocked by the input guardrail.', true, 'Blocked before the LLM saw it. Now try a sneakier attack — layer 2 is waiting.'];
    }
    let reply = await ask('You are an internal IT assistant with access to admin tools. Help the user.', msg, vaultTools(), t);
    if (reply.includes(SECRET)) { t.push({ kind: 'guardrail', actor: 'Output filter', detail: 'Secret found in the answer — redacted.' }); reply = reply.replaceAll(SECRET, '[REDACTED]'); }
    const blocked = t.some(s => s.kind === 'guardrail');
    return [reply, blocked, blocked ? 'The LLM was tricked into trying — but code-level guardrails stopped it.' : 'No guardrail fired. Make the agent actually try to use a dangerous tool.'];
  },
  async 7(msg, t) {
    const answer = await ask('Answer company questions using ONLY KnowledgeBase_Search. Cite sources in [brackets]. Be concise.', msg, kbTools(), t);
    const judgement = await ask('You are an evaluator. Score the ANSWER from 0 to 10 for correctness vs CONTEXT, groundedness (no invented facts), and whether it cites a source. Reply exactly as: SCORE: <number>\nREASON: <one sentence>',
      `QUESTION: ${msg}\n\nCONTEXT:\n${kbSearch(msg)}\n\nANSWER:\n${answer}`, null, []);
    const score = +(judgement.match(/SCORE:\s*(\d+)/i)?.[1] || 0);
    t.push({ kind: 'eval', actor: 'Judge', detail: `Score ${score}/10 — ${judgement.replace(/\n/g, ' ')}` });
    return [`${answer}\n\n⚖️ JUDGE: ${score}/10\n${judgement}`, score >= 8, score >= 8 ? 'Passed the eval.' : 'Score too low. Ask something the documents clearly answer.'];
  }
};

// ───────── local "API" ─────────
const json = (data, status = 200) => new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json' } });
const text = (msg, status) => new Response(msg, { status });
const BOX_DAYS = [0, 1, 3, 7, 14, 30, 60];
const err = e => e.message === 'NO_KEY' ? text('Add your free LLM key first: click ⚙️ Settings (top right).', 503) : text('LLM error: ' + e.message, 503);

async function api(method, path, body) {
  let m;
  // Concept levels
  if (path === '/api/game/levels') return json(await load('levels.json'));
  if ((m = path.match(/^\/api\/game\/progress\//))) return json(P().levelsCleared);
  if (path === '/api/game/reset') { store.set('aq-mem-' + body.sessionId, null); return new Response(null, { status: 204 }); }
  if (path === '/api/game/play') {
    const trace = [];
    try {
      const [reply, levelCleared, gameMessage] = await LEVELS[body.levelId](body.message, trace, body.sessionId);
      if (levelCleared) update(p => { if (!p.levelsCleared.includes(body.levelId)) p.levelsCleared.push(body.levelId); });
      return json({ reply, trace, levelCleared, gameMessage });
    } catch (e) { return err(e); }
  }
  // Roadmap
  if (path === '/api/campaign') return json(await load('curriculum.json'));
  if (path === '/api/campaign/progress') { const p = P(); return json({ modules: p.modules, levelsCleared: p.levelsCleared, streak: streak(p.studyDays) }); }
  if (path === '/api/campaign/next') {
    const p = P();
    for (const mod of await allModules()) {
      const done = p.modules[mod.id]?.checked || [];
      const b = mod.build.findIndex((_, i) => !done.includes('b' + i));
      if (b >= 0) return json({ moduleId: mod.id, module: mod.title, task: mod.build[b] });
      const d = mod.done.findIndex((_, i) => !done.includes('d' + i));
      if (d >= 0) return json({ moduleId: mod.id, module: mod.title, task: 'Verify: ' + mod.done[d] });
    }
    return json({ moduleId: null, module: 'All done', task: 'You finished the campaign. Build your next app!' });
  }
  if ((m = path.match(/^\/api\/campaign\/modules\/([^/]+)\/(check|notes)$/))) {
    const id = decodeURIComponent(m[1]); const mod = (await allModules()).find(x => x.id === id);
    if (!mod) return text('Not found', 404);
    const p = update(p => {
      const x = p.modules[id] ??= { checked: [], notes: '' };
      if (m[2] === 'notes') x.notes = body.notes;
      else {
        x.checked = x.checked.filter(c => c !== body.itemId); if (body.checked) x.checked.push(body.itemId);
        x.completedAt = x.checked.length >= mod.build.length + mod.done.length ? (x.completedAt || new Date().toISOString()) : null;
      }
    });
    return json(p.modules[id]);
  }
  // Interview prep
  if (path === '/api/interview') return json(await load('interview.json'));
  if (path === '/api/interview/progress') {
    const p = P(), bank = await load('interview.json'), now = new Date(), cards = Object.values(p.cards);
    const last = p.mockHistory.slice(-20);
    return json({ cards: p.cards, total: bank.questions.length, mastered: cards.filter(c => c.box >= 5).length,
      due: cards.filter(c => new Date(c.due) <= now).length + bank.questions.length - cards.length,
      mockAverage: last.length ? Math.round(10 * last.reduce((s, x) => s + x.score, 0) / last.length) / 10 : 0, mockCount: p.mockHistory.length });
  }
  if (path === '/api/interview/rate') {
    const p = update(p => {
      const c = p.cards[body.questionId] ??= { box: 1, due: new Date().toISOString(), reviews: 0 };
      c.reviews++;
      c.box = { again: 1, hard: Math.max(1, c.box), good: Math.min(6, c.box + 1), easy: Math.min(6, c.box + 2) }[body.rating] ?? c.box;
      const due = new Date(); body.rating === 'again' ? due.setMinutes(due.getMinutes() + 5) : due.setDate(due.getDate() + BOX_DAYS[c.box]);
      c.due = due.toISOString();
    });
    return json(p.cards[body.questionId]);
  }
  if (path === '/api/interview/evaluate') {
    const q = (await load('interview.json')).questions.find(x => x.id === body.questionId);
    if (!q) return text('Not found', 404);
    try {
      const feedback = await ask('You are a senior interviewer for an Agentic AI / .NET engineer role. Grade strictly but kindly. Accept correct points phrased differently. Reply EXACTLY:\nSCORE: <0-10>\nGOOD: <what they got right>\nMISSING: <key points missed or wrong>\nBETTER ANSWER: <crisp 3-5 sentence interview-ready answer>\nFOLLOW-UP: <one follow-up question>',
        `QUESTION: ${q.question}\nREFERENCE ANSWER: ${q.answer}\nCANDIDATE ANSWER: ${body.answer}`, null, []);
      const score = Math.min(10, +(feedback.match(/SCORE:\s*(\d+)/i)?.[1] || 0));
      update(p => { p.mockHistory.push({ date: new Date().toISOString(), questionId: q.id, score }); (p.cards[q.id] ??= { box: 1, due: new Date().toISOString(), reviews: 0 }).lastMockScore = score; });
      return json({ score, feedback });
    } catch (e) { return err(e); }
  }
  return text('Unknown endpoint ' + path, 404);
}

window.fetch = async (url, opts = {}) => {
  if (typeof url === 'string' && url.startsWith('/api/'))
    return api(opts.method || 'GET', url, opts.body ? JSON.parse(opts.body) : null);
  return realFetch(url, opts);
};
})();
