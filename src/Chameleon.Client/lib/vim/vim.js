import { Extension } from '@tiptap/core';
import { Plugin, TextSelection } from '@tiptap/pm/state';
import { Decoration, DecorationSet } from '@tiptap/pm/view';
import {
  model, lineOf, lineStart, lineEnd, firstNonBlank, findChar, moveTarget,
  wordEndBack, wordEnd, cls,
} from './motions.js';

// Vim modes on a ProseMirror doc. onChange(mode) fires after each vim-driven change.
export function Vim(onChange = () => {}) {
  const S = {
    mode: 'normal', cur: 0, anchor: 0, goal: 0,
    count: '', opCnt: 0, op: null, pend: null,
    reg: { text: '', lw: false },
  };

  const mapIdx = (m, pos) => { for (let k = 0; k < m.n; k++) if (m.P[k] >= pos) return k; return m.n; };
  const posAt = (m, k) => (k < m.n ? m.P[k] : m.end);
  const clampN = (m, i) => {
    if (!m.n) return 0;
    const s = lineStart(m, i), e = lineEnd(m, i);
    return Math.min(Math.max(i, s), Math.max(s, e - 1));
  };
  const takeCount = () => { const c = parseInt(S.count || '1', 10); S.count = ''; return c; };

  function place(view, tr, idx) {
    const m = model(tr.doc);
    S.cur = Math.max(0, Math.min(idx, m.n));
    tr.setSelection(TextSelection.create(tr.doc, posAt(m, S.cur)));
    view.dispatch(tr.setMeta('vim', 1));
    onChange(S.mode, S.cur);
  }

  function insertMulti(tr, pos, text) {
    let p = pos;
    text.split('\n').forEach((part, i) => {
      if (i > 0) { tr.split(p); p += 2; }
      if (part) { tr.insertText(part, p); p += part.length; }
    });
    return p;
  }

  function textOfLine(m, L) { return m.T.slice(m.starts[L], lineEnd(m, m.starts[L])).join(''); }

  // charwise [a, b) on the flat index
  function applyRange(view, op, a, b) {
    const m = model(view.state.doc);
    a = Math.max(0, Math.min(a, m.n)); b = Math.max(a, Math.min(b, m.n));
    const text = m.T.slice(a, b).join('');
    if (op === 'y') {
      S.reg = { text, lw: false };
      S.mode = 'normal';
      return place(view, view.state.tr, a);
    }
    const from = posAt(m, a), to = posAt(m, b);
    const tr = view.state.tr.delete(from, to);
    S.reg = { text, lw: false };
    S.mode = op === 'c' ? 'insert' : 'normal';
    const m2 = model(tr.doc);
    const idx = mapIdx(m2, from);
    place(view, tr, S.mode === 'insert' ? idx : clampN(m2, idx));
  }

  // linewise over lines L1..L2
  function applyLines(view, op, L1, L2) {
    const m = model(view.state.doc);
    const last = m.starts.length - 1;
    L1 = Math.max(0, Math.min(L1, last)); L2 = Math.max(L1, Math.min(L2, last));
    const lines = [];
    for (let k = L1; k <= L2; k++) lines.push(textOfLine(m, k));
    S.reg = { text: lines.join('\n'), lw: true };
    if (op === 'y') { S.mode = 'normal'; return place(view, view.state.tr, m.starts[L1]); }
    if (op === 'c') {
      const from = posAt(m, m.starts[L1]), to = posAt(m, lineEnd(m, m.starts[L2]));
      const tr = view.state.tr.delete(from, to);
      S.mode = 'insert';
      return place(view, tr, mapIdx(model(tr.doc), from));
    }
    let a, b;
    if (L2 < last) { a = m.starts[L1]; b = m.starts[L2 + 1]; }
    else if (L1 > 0) { a = m.starts[L1] - 1; b = m.n; }
    else { a = 0; b = m.n; }
    const from = posAt(m, a), to = posAt(m, b);
    const tr = view.state.tr.delete(from, to);
    S.mode = 'normal';
    const m2 = model(tr.doc);
    place(view, tr, clampN(m2, mapIdx(m2, from)));
  }

  function paste(view, after) {
    if (!S.reg.text && !S.reg.lw) return;
    const m = model(view.state.doc);
    const { schema } = view.state;
    const tr = view.state.tr;
    if (S.reg.lw) {
      const L = lineOf(m, S.cur);
      const bl = m.blocks[L];
      const at = after ? bl.pos + bl.size : bl.pos;
      const nodes = S.reg.text.split('\n').map((t) => schema.nodes.paragraph.create(null, t ? schema.text(t) : null));
      tr.insert(at, nodes);
      const m2 = model(tr.doc);
      const firstLine = L + (after ? 1 : 0);
      return place(view, tr, firstNonBlank(m2, m2.starts[firstLine]));
    }
    const k = after && m.n && m.T[S.cur] !== '\n' ? S.cur + 1 : S.cur;
    const end = insertMulti(tr, posAt(m, k), S.reg.text);
    const m2 = model(tr.doc);
    place(view, tr, Math.max(0, mapIdx(m2, end) - 1));
  }

  function enterInsert(view, idx) {
    S.mode = 'insert';
    place(view, view.state.tr, idx);
  }

  function openLine(view, below) {
    const m = model(view.state.doc);
    const bl = m.blocks[lineOf(m, S.cur)];
    const at = below ? bl.pos + bl.size : bl.pos;
    const tr = view.state.tr.insert(at, view.state.schema.nodes.paragraph.create());
    S.mode = 'insert';
    const m2 = model(tr.doc);
    place(view, tr, mapIdx(m2, at + 1));
  }

  function onKey(view, e, ed) {
    const k = e.key;

    if (S.mode === 'insert') {
      if (k !== 'Escape') return false;
      e.preventDefault();
      const m = model(view.state.doc);
      const idx = mapIdx(m, view.state.selection.head);
      S.mode = 'normal';
      return place(view, view.state.tr, Math.max(lineStart(m, idx), idx - 1)), true;
    }

    if (e.metaKey || e.altKey) return false;
    if (e.ctrlKey) {
      if (k === 'r') { e.preventDefault(); ed.commands.redo(); return true; }
      return false;
    }
    if (k.startsWith('Arrow')) return false;
    e.preventDefault();
    if (k.length > 1 && k !== 'Escape' && k !== 'Backspace') return true; // ignore Shift etc.

    const m = model(view.state.doc);
    const key = k === 'Backspace' ? 'h' : k;

    if (key === 'Escape') {
      S.count = ''; S.op = null; S.pend = null; S.opCnt = 0;
      S.mode = 'normal';
      return place(view, view.state.tr, clampN(m, S.cur)), true;
    }

    // Character argument: r, f/F/t/T, g-prefix
    if (S.pend) {
      const p = S.pend; S.pend = null;
      if (p === 'g') {
        if (key === 'g' || key === 'e' || key === 'E') {
          const op = S.op; S.op = null;
          const cnt = (S.opCnt || 1) * takeCount(); S.opCnt = 0;
          if (key === 'g') {
            const L = cnt > 1 ? Math.min(cnt - 1, m.starts.length - 1) : 0;
            const to = firstNonBlank(m, m.starts[L]);
            if (op) return applyRange(view, op, Math.min(S.cur, to), Math.max(S.cur, to) + 1), true;
            S.goal = to - m.starts[L];
            return place(view, view.state.tr, to), true;
          }
          let to = S.cur;
          for (let c = 0; c < cnt; c++) to = wordEndBack(m, to, key === 'E');
          if (op) return applyRange(view, op, Math.min(S.cur, to), Math.max(S.cur, to) + 1), true;
          return place(view, view.state.tr, clampN(m, to)), true;
        }
        S.op = null; S.count = '';
        return true;
      }
      if (p === 'r') {
        takeCount();
        if (S.cur < m.n && m.T[S.cur] !== '\n' && key.length === 1) {
          const tr = view.state.tr.insertText(key, posAt(m, S.cur), posAt(m, S.cur + 1));
          return place(view, tr, S.cur), true;
        }
        return true;
      }
      // f F t T
      if (key.length !== 1) { S.op = null; S.opCnt = 0; S.count = ''; return true; }
      const op = S.op; S.op = null;
      const cnt = (S.opCnt || 1) * takeCount(); S.opCnt = 0;
      S.lastFind = { k: p, ch: key };
      let j = S.cur;
      for (let c = 0; c < cnt; c++) {
        const f = findChar(m, j, p, key);
        if (f < 0) return true;
        j = f;
      }
      if (op) {
        let a, b;
        if (p === 'f') { a = S.cur; b = j + 1; }
        else if (p === 't') { a = S.cur; b = j; }
        else if (p === 'F') { a = j; b = S.cur; }
        else { a = j + 1; b = S.cur; }
        return applyRange(view, op, a, b), true;
      }
      const to = p === 't' ? j - 1 : p === 'T' ? j + 1 : j;
      return place(view, view.state.tr, clampN(m, to)), true;
    }

    // Counts
    if (/[1-9]/.test(key) || (key === '0' && S.count)) { S.count += key; return true; }

    const isVis = S.mode !== 'normal';

    // Operator pending (d, c, y)
    if (S.op) {
      const op = S.op;
      if (key === op) {
        const cnt = (S.opCnt || 1) * takeCount(); S.opCnt = 0; S.op = null;
        const L = lineOf(m, S.cur);
        return applyLines(view, op, L, Math.min(L + cnt - 1, m.starts.length - 1)), true;
      }
      if ('fFtT'.includes(key)) { S.pend = key; return true; }
      if (key === 'g') { S.pend = 'g'; return true; }
      if (key === 'j' || key === 'k') {
        const cnt = (S.opCnt || 1) * takeCount(); S.opCnt = 0; S.op = null;
        const t = moveTarget(m, S.cur, key, cnt, true, S.goal);
        const [L1, L2] = t.lines.sort((x, y) => x - y);
        return applyLines(view, op, L1, L2), true;
      }
      const cnt = (S.opCnt || 1) * takeCount(); S.opCnt = 0; S.op = null;
      const t = moveTarget(m, S.cur, key, cnt, true, S.goal);
      if (!t) return true;
      let to = t.to;
      if (op === 'c' && key === 'w') return applyRange(view, op, S.cur, cwEnd(m, S.cur, false) + 1), true;
      const a = Math.min(S.cur, to), b = Math.max(S.cur, to) + (t.incl ? 1 : 0);
      return applyRange(view, op, a, b), true;
    }

    // Motions
    const motionKeys = 'hjklwWbBeE0^$';
    if (motionKeys.includes(key)) {
      const cnt = takeCount();
      const t = moveTarget(m, S.cur, key, cnt, false, S.goal);
      if (!t) return true;
      if (key !== 'j' && key !== 'k') S.goal = key === '$' ? Infinity : t.to - lineStart(m, t.to);
      return place(view, view.state.tr, clampN(m, t.to)), true;
    }
    if (key === 'G') {
      const cnt = takeCount();
      const L = cnt > 1 ? Math.min(cnt - 1, m.starts.length - 1) : m.starts.length - 1;
      const to = firstNonBlank(m, m.starts[L]);
      return place(view, view.state.tr, to), true;
    }

    // Visual mode operators
    if (isVis && 'dxcsy'.includes(key)) {
      const op = key === 'x' ? 'd' : key === 's' ? 'c' : key;
      const a = Math.min(S.anchor, S.cur), b = Math.max(S.anchor, S.cur);
      if (S.mode === 'vline') applyLines(view, op, lineOf(m, a), lineOf(m, b));
      else applyRange(view, op, a, b + 1);
      return true;
    }
    if (isVis && key === 'o') { const t = S.anchor; S.anchor = S.cur; return place(view, view.state.tr, t), true; }
    if (isVis && key === 'v') { S.mode = S.mode === 'visual' ? 'normal' : 'visual'; return place(view, view.state.tr, S.cur), true; }
    if (isVis && key === 'V') { S.mode = S.mode === 'vline' ? 'normal' : 'vline'; return place(view, view.state.tr, S.cur), true; }

    const cnt = takeCount();
    switch (key) {
      case 'd': case 'c': case 'y':
        S.op = key; S.opCnt = cnt; return true;
      case 'x': applyRange(view, 'd', S.cur, S.cur + cnt); return true;
      case 'X': applyRange(view, 'd', Math.max(lineStart(m, S.cur), S.cur - cnt), S.cur); return true;
      case 'D': applyRange(view, 'd', S.cur, lineEnd(m, S.cur)); return true;
      case 'C': applyRange(view, 'c', S.cur, lineEnd(m, S.cur)); return true;
      case 's': applyRange(view, 'c', S.cur, S.cur + cnt); return true;
      case 'S': applyLines(view, 'c', lineOf(m, S.cur), lineOf(m, S.cur)); return true;
      case 'i': enterInsert(view, S.cur); return true;
      case 'a': enterInsert(view, m.n && m.T[S.cur] !== '\n' ? S.cur + 1 : S.cur); return true;
      case 'I': enterInsert(view, firstNonBlank(m, S.cur)); return true;
      case 'A': enterInsert(view, lineEnd(m, S.cur)); return true;
      case 'o': openLine(view, true); return true;
      case 'O': openLine(view, false); return true;
      case 'p': paste(view, true); return true;
      case 'P': paste(view, false); return true;
      case 'u': ed.commands.undo(); return true;
      case 'v': S.mode = 'visual'; S.anchor = S.cur; return place(view, view.state.tr, S.cur), true;
      case 'V': S.mode = 'vline'; S.anchor = S.cur; return place(view, view.state.tr, S.cur), true;
      case 'r': case 'f': case 'F': case 't': case 'T': case 'g':
        S.pend = key; S.count = String(cnt); return true;
      case '~': {
        if (S.cur < m.n && m.T[S.cur] !== '\n') {
          const ch = m.T[S.cur];
          const t = ch === ch.toUpperCase() ? ch.toLowerCase() : ch.toUpperCase();
          const tr = view.state.tr.insertText(t, posAt(m, S.cur), posAt(m, S.cur + 1));
          return place(view, tr, Math.min(S.cur + 1, lineEnd(model(tr.doc), S.cur) - 1)), true;
        }
        return true;
      }
      case 'J': {
        const e = lineEnd(m, S.cur);
        if (e >= m.n) return true;
        const tr = view.state.tr.delete(posAt(m, e), posAt(m, e + 1));
        const m2 = model(tr.doc);
        return place(view, tr, clampN(m2, mapIdx(m2, posAt(m, e)))), true;
      }
      case ';': case ',': {
        if (!S.lastFind) return true;
        const { k: p, ch } = S.lastFind;
        const dir = key === ';' ? p : { f: 'F', F: 'f', t: 'T', T: 't' }[p];
        const f = findChar(m, S.cur, dir, ch);
        if (f < 0) return true;
        return place(view, view.state.tr, dir === 't' ? f - 1 : dir === 'T' ? f + 1 : f), true;
      }
      default:
        return true;
    }
  }

  // cw behaves like ce on a word, and like cl on blanks
  function cwEnd(m, i, big) {
    const T = m.T, c = cls(T[i], big);
    if (c === 0) return i;
    if (i + 1 >= m.n || cls(T[i + 1], big) !== c) return i;
    return wordEnd(m, i, big);
  }

  const ext = Extension.create({
    name: 'vim',
    addProseMirrorPlugins() {
      const ed = this.editor;
      return [
        new Plugin({
          props: {
            handleKeyDown: (view, e) => onKey(view, e, ed),
            attributes: () => (S.mode === 'insert' ? {} : { class: 'vim-normal' }),
            decorations: (state) => {
              if (S.mode === 'insert') return null;
              const m = model(state.doc);
              const decs = [];
              if (S.mode === 'normal') {
                if (S.cur < m.n && m.T[S.cur] !== '\n') {
                  decs.push(Decoration.inline(m.P[S.cur], m.P[S.cur] + 1, { class: 'vim-cursor' }));
                } else {
                  const el = document.createElement('span');
                  el.className = 'vim-cursor vim-cursor-empty';
                  el.textContent = ' ';
                  decs.push(Decoration.widget(posAt(m, S.cur), el, { side: -1 }));
                }
              } else {
                let a = Math.min(S.anchor, S.cur), b = Math.max(S.anchor, S.cur);
                if (S.mode === 'vline') { a = m.starts[lineOf(m, a)]; b = lineEnd(m, b); }
                for (let k = a; k <= b && k < m.n; k++) {
                  if (m.T[k] !== '\n') decs.push(Decoration.inline(m.P[k], m.P[k] + 1, { class: 'vim-sel' }));
                }
                if (S.cur < m.n && m.T[S.cur] !== '\n') decs.push(Decoration.inline(m.P[S.cur], m.P[S.cur] + 1, { class: 'vim-cursor' }));
              }
              return DecorationSet.create(state.doc, decs);
            },
          },
          view() {
            return {
              update(v) {
                if (S.mode === 'insert' || !v.state.selection.empty) return;
                const m = model(v.state.doc);
                const h = mapIdx(m, v.state.selection.head);
                if (h !== S.cur) { S.cur = h; S.goal = h - lineStart(m, h); }
              },
            };
          },
        }),
      ];
    },
  });

  return { extension: ext, state: S };
}
