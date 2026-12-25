// Pure helpers. The document is flattened to one char array T, with '\n' between
// paragraphs. P[k] is the ProseMirror position of T[k]; starts[L] is the first index of line L.
const WORD = /[\p{L}\p{N}_]/u;

export function cls(c, big) {
  if (c === undefined || c === '\n' || c === ' ' || c === '\t' || c === '\u00a0') return 0;
  if (big) return 1;
  return WORD.test(c) ? 1 : 2;
}

export function model(doc) {
  const T = [], P = [], starts = [], blocks = [];
  let lastEnd = 0, first = true;
  doc.forEach((block, bOff) => {
    if (!block.isTextblock) return;
    if (!first) { T.push('\n'); P.push(lastEnd); }
    first = false;
    starts.push(T.length);
    blocks.push({ pos: bOff, size: block.nodeSize });
    block.forEach((child, off) => {
      const s = child.text || '';
      for (let i = 0; i < s.length; i++) { T.push(s[i]); P.push(bOff + 1 + off + i); }
    });
    lastEnd = bOff + block.nodeSize - 1;
  });
  if (!starts.length) { starts.push(0); blocks.push({ pos: 0, size: 2 }); }
  return { T, P, starts, blocks, n: T.length, end: doc.content.size - 1 };
}

export function lineOf(m, i) {
  let L = 0;
  for (let k = 0; k < m.starts.length; k++) if (m.starts[k] <= i) L = k;
  return L;
}
export function lineEnd(m, i) {
  let e = i;
  while (e < m.n && m.T[e] !== '\n') e++;
  return e;
}
export function lineStart(m, i) { return m.starts[lineOf(m, i)]; }
export function firstNonBlank(m, i) {
  const s = lineStart(m, i), e = lineEnd(m, i);
  let j = s;
  while (j < e && (m.T[j] === ' ' || m.T[j] === '\t')) j++;
  return j < e ? j : Math.max(s, e - 1);
}

export function wordFwd(m, i, big) {
  const T = m.T, n = m.n;
  let j = i;
  const c = cls(T[i], big);
  if (c !== 0) while (j < n && T[j] !== '\n' && cls(T[j], big) === c) j++;
  while (j < n && cls(T[j], big) === 0) {
    if (T[j] === '\n' && j > i && (j === 0 || T[j - 1] === '\n')) return j; // empty line is a stop
    j++;
  }
  return j;
}
export function wordBack(m, i, big) {
  const T = m.T;
  if (i <= 0) return 0;
  let j = i - 1;
  while (j > 0 && cls(T[j], big) === 0) j--;
  const c = cls(T[j], big);
  if (c !== 0) while (j > 0 && cls(T[j - 1], big) === c) j--;
  return j;
}
export function wordEnd(m, i, big) {
  const T = m.T, n = m.n;
  let j = i + 1;
  while (j < n && cls(T[j], big) === 0) j++;
  if (j >= n) return Math.max(0, n - 1);
  const c = cls(T[j], big);
  while (j + 1 < n && cls(T[j + 1], big) === c) j++;
  return j;
}
export function wordEndBack(m, i, big) {
  const T = m.T;
  let j = i;
  const c = cls(T[i], big);
  if (c !== 0) while (j > 0 && cls(T[j - 1], big) === c) j--;
  j--;
  while (j > 0 && cls(T[j], big) === 0) j--;
  return Math.max(0, j);
}
export function findChar(m, i, k, ch) {
  const s = lineStart(m, i), e = lineEnd(m, i);
  if (k === 'f' || k === 't') { for (let j = i + 1; j < e; j++) if (m.T[j] === ch) return j; }
  else { for (let j = i - 1; j >= s; j--) if (m.T[j] === ch) return j; }
  return -1;
}

// Returns { to, incl } for a motion key, or null. `to` may be m.n when an operator runs to the end.
export function moveTarget(m, i, key, cnt, op, goal) {
  const rep = (f) => { let x = i; for (let c = 0; c < cnt; c++) x = f(x); return x; };
  switch (key) {
    case 'h': return { to: Math.max(lineStart(m, i), i - cnt), incl: false };
    case 'l': {
      const e = lineEnd(m, i);
      const lim = op ? e : Math.max(lineStart(m, i), e - 1);
      return { to: Math.min(lim, i + cnt), incl: false };
    }
    case 'w': case 'W': return { to: rep(x => wordFwd(m, x, key === 'W')), incl: false };
    case 'b': case 'B': return { to: rep(x => wordBack(m, x, key === 'B')), incl: false };
    case 'e': case 'E': return { to: rep(x => wordEnd(m, x, key === 'E')), incl: true };
    case '0': return { to: lineStart(m, i), incl: false };
    case '^': return { to: firstNonBlank(m, i), incl: false };
    case '$': return { to: Math.max(lineStart(m, i), lineEnd(m, i) - 1), incl: true };
    case 'j': case 'k': {
      const L = lineOf(m, i), last = m.starts.length - 1;
      const t = Math.max(0, Math.min(last, key === 'j' ? L + cnt : L - cnt));
      const s = m.starts[t], len = lineEnd(m, s) - s;
      const col = Math.min(goal, Math.max(0, op ? len : len - 1));
      return { to: s + col, incl: false, lines: [L, t] };
    }
    default: return null;
  }
}
