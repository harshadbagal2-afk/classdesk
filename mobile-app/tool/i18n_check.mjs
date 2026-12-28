#!/usr/bin/env node
/**
 * Translation coverage check for the Flutter app (needs Node 20+).
 *
 *   node tool/i18n_check.mjs                              # whole app
 *   node tool/i18n_check.mjs lib/features/student          # only some files/folders
 *   node tool/i18n_check.mjs --hardcoded lib/features/...  # also list English not wrapped in tr()
 *
 * Reports texts passed to context.tr / ref.tr / trIn that have no Hindi or Marathi entry in
 * lib/l10n/strings_*.dart, placeholder mismatches, and keys that use Dart `$` interpolation
 * (use {placeholders} instead), and the same English text translated differently in two strings
 * files (the file merged last in lib/l10n/registry.dart would silently win — use a context key such
 * as 'P::period' when the meaning really differs). Exit code 1 when anything is missing or conflicts.
 */
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';

const root = resolve(import.meta.dirname, '..');
const args = process.argv.slice(2);
const showHardcoded = args.includes('--hardcoded');
const targets = args.filter((a) => !a.startsWith('--')).map((a) => resolve(root, a));
const l10nDir = join(root, 'lib', 'l10n');

function walk(p, out = []) {
  const st = statSync(p);
  if (st.isFile()) {
    if (p.endsWith('.dart') && !p.startsWith(l10nDir)) out.push(p);
    return out;
  }
  for (const name of readdirSync(p)) walk(join(p, name), out);
  return out;
}
const files = (targets.length ? targets : [join(root, 'lib')]).flatMap((p) => walk(p));

// ---- dictionaries: one entry per line  'key': 'value',  -----------------
const unesc = (s) => s.replace(/\\n/g, '\n').replace(/\\(['"$\\])/g, '$1');
const entryRe = /^\s*(?:'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)")\s*:\s*(?:'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)")\s*,?\s*(\/\/.*)?$/;
const dict = { hi: {}, mr: {} };
const origin = { hi: {}, mr: {} };
const conflicts = [];
for (const name of readdirSync(l10nDir).filter((n) => /^strings_.*\.dart$/.test(n))) {
  let lang = null;
  readFileSync(join(l10nDir, name), 'utf8').split('\n').forEach((ln, i) => {
    const head = ln.match(/Map<String,\s*String>\s+(hi|mr)\w*\s*=/);
    if (head) { lang = head[1]; return; }
    if (/^\s*};/.test(ln)) { lang = null; return; }
    if (!lang) return;
    const m = ln.match(entryRe);
    if (m) {
      const k = unesc(m[1] ?? m[2]);
      const v = unesc(m[3] ?? m[4]);
      if (k in dict[lang] && dict[lang][k] !== v && origin[lang][k] !== name) conflicts.push(`[${lang}] ${JSON.stringify(k)}: ${origin[lang][k]} ${JSON.stringify(dict[lang][k])}  vs  ${name} ${JSON.stringify(v)}`);
      dict[lang][k] = v;
      origin[lang][k] = name;
    }
    else if (ln.trim() && !ln.trim().startsWith('//')) console.log(`? ${name}:${i + 1} not parsed (keep one entry per line): ${ln.trim().slice(0, 80)}`);
  });
}

// ---- tr keys ---------------------------------------------------------------
const keys = new Map();
const dollar = [];
for (const f of files) {
  const src = readFileSync(f, 'utf8');
  const lines = src.split('\n');
  for (const m of src.matchAll(/\b(?:context|ctx|ref|c)\.tr\(\s*(?:'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)")|\btrIn\(\s*[^,]+,\s*(?:'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)")/g)) {
    const raw = m[1] ?? m[2] ?? m[3] ?? m[4];
    const line = src.slice(0, m.index).split('\n').length;
    if (/^\s*\/\//.test(lines[line - 1])) continue;
    const where = `${relative(root, f)}:${line}`;
    if (/(^|[^\\])\$/.test(raw)) { dollar.push(`${where}  ${raw}`); continue; }
    const key = unesc(raw);
    if (!keys.has(key)) keys.set(key, []);
    keys.get(key).push(where);
  }
}

const ph = (s) => [...s.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort().join(',');
const missing = { hi: [], mr: [] };
const bad = [];
for (const [k, where] of keys) {
  for (const lang of ['hi', 'mr']) {
    const v = dict[lang][k];
    if (v === undefined) missing[lang].push([k, where[0]]);
    else if (ph(v) !== ph(k)) bad.push(`[${lang}] ${JSON.stringify(k)} → ${JSON.stringify(v)}  ← ${where[0]}`);
  }
}

// ---- hard-coded English heuristics -------------------------------------------
const hard = [];
if (showHardcoded) {
  const re = /\b(Text|labelText|hintText|helperText|tooltip|title|message|subtitle|label|semanticLabel|content|errorText)\s*[:(]\s*(?:const\s+)?(?:Text\(\s*)?(?:'([^'$\n]*[A-Za-z]{2,}[^'\n]*)'|"([^"$\n]*[A-Za-z]{2,}[^"\n]*)")/g;
  for (const f of files) {
    readFileSync(f, 'utf8').split('\n').forEach((ln, i) => {
      if (/^\s*\/\//.test(ln) || /\.tr\(/.test(ln) && !/(Text|label|title)\(\s*['"]/.test(ln.replace(/\.tr\([^)]*\)/g, ''))) return;
      for (const m of ln.matchAll(re)) hard.push(`${relative(root, f)}:${i + 1}  ${m[1]}: ${m[2] ?? m[3]}`);
    });
  }
}

console.log(`Scanned ${files.length} files · ${keys.size} translated texts · dictionaries: ${Object.keys(dict.hi).length} hi / ${Object.keys(dict.mr).length} mr`);
for (const lang of ['hi', 'mr']) {
  if (missing[lang].length) {
    console.log(`\n✗ Missing ${lang} (${missing[lang].length}):`);
    for (const [k, w] of missing[lang]) console.log(`  ${JSON.stringify(k)}   ← ${w}`);
  }
}
if (bad.length) { console.log(`\n✗ Placeholder mismatch (${bad.length}):`); bad.forEach((b) => console.log(`  ${b}`)); }
if (conflicts.length) { console.log(`\n✗ Same English text, different translations (${conflicts.length}):`); conflicts.forEach((c) => console.log(`  ${c}`)); }
if (dollar.length) { console.log(`\n✗ tr() text uses $ interpolation — use {placeholders} (${dollar.length}):`); dollar.forEach((d) => console.log(`  ${d}`)); }
if (showHardcoded) {
  console.log(hard.length ? `\n? Possibly hard-coded English (${hard.length}):` : '\n✓ No hard-coded English found');
  hard.forEach((h) => console.log(`  ${h}`));
}
const failed = missing.hi.length + missing.mr.length + bad.length + dollar.length + conflicts.length > 0;
console.log(failed ? '' : '\n✓ Every tr() text has Hindi and Marathi translations');
if (failed) process.exitCode = 1;
