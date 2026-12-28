#!/usr/bin/env node
/**
 * Translation coverage check for the admin web.
 *
 *   node scripts/i18n-check.mjs                       # whole app
 *   node scripts/i18n-check.mjs src/features/fees      # only some files/folders
 *   node scripts/i18n-check.mjs --hardcoded src/...    # also list English text that is not wrapped in tr()
 *
 * Reports
 *  - missing:      tr('…') texts with no Hindi or Marathi entry in src/locales/*.json
 *  - placeholders: translations whose {placeholders} differ from the English text
 *  - conflicts:    the same English text translated differently in two locale files (the file that
 *                  sorts last would silently win). Same word, different meaning? Use a context key:
 *                  tr('Grade::verb') shows "Grade" in English but has its own translation.
 *  - hardcoded:    (with --hardcoded) likely user-visible English that is not wrapped in tr()
 * Exit code 1 when anything is missing or broken, so it can run in CI.
 */
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';

const root = resolve(import.meta.dirname, '..');
const args = process.argv.slice(2);
const showHardcoded = args.includes('--hardcoded');
const targets = args.filter((a) => !a.startsWith('--')).map((a) => resolve(root, a));
const scanRoots = targets.length ? targets : [join(root, 'src')];

function walk(p, out = []) {
  const st = statSync(p);
  if (st.isFile()) {
    if (/\.(tsx?|jsx?)$/.test(p) && !p.includes(`${join('src', 'locales')}`)) out.push(p);
    return out;
  }
  for (const name of readdirSync(p)) {
    if (name === 'node_modules' || name === 'locales') continue;
    walk(join(p, name), out);
  }
  return out;
}

const files = scanRoots.flatMap((p) => walk(p));

// ---- locale dictionaries -------------------------------------------------
const localeDir = join(root, 'src', 'locales');
const dict = { hi: {}, mr: {} };
const origin = { hi: {}, mr: {} }; // key -> file that defined it
const conflicts = [];
for (const name of readdirSync(localeDir).filter((n) => n.endsWith('.json')).sort()) {
  let json;
  try {
    json = JSON.parse(readFileSync(join(localeDir, name), 'utf8'));
  } catch (e) {
    console.error(`✗ src/locales/${name} is not valid JSON: ${e.message}`);
    process.exitCode = 1;
    continue;
  }
  for (const lang of ['hi', 'mr']) {
    for (const [k, v] of Object.entries(json[lang] ?? {})) {
      if (k in dict[lang] && dict[lang][k] !== v) conflicts.push([lang, k, origin[lang][k], dict[lang][k], name, v]);
      dict[lang][k] = v;
      origin[lang][k] = name;
    }
  }
}

// ---- extract tr('…') keys ------------------------------------------------
const unescape = (s) => s.replace(/\\n/g, '\n').replace(/\\(['"`\\])/g, '$1');
const keyRe = /\btr\(\s*(?:'((?:\\.|[^'\\])*)'|"((?:\\.|[^"\\])*)"|`((?:\\.|[^`\\$])*)`)/g;
const keys = new Map(); // key -> [file:line]
for (const f of files) {
  const src = readFileSync(f, 'utf8');
  const srcLines = src.split('\n');
  for (const m of src.matchAll(keyRe)) {
    const raw = m[1] ?? m[2] ?? m[3];
    const key = unescape(raw);
    const line = src.slice(0, m.index).split('\n').length;
    if (/^\s*(\*|\/\/|\/\*)/.test(srcLines[line - 1])) continue; // examples in comments
    const where = `${relative(root, f)}:${line}`;
    if (!keys.has(key)) keys.set(key, []);
    keys.get(key).push(where);
  }
}

const placeholders = (s) => [...s.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort().join(',');
const missing = { hi: [], mr: [] };
const badPh = [];
for (const [key, where] of keys) {
  for (const lang of ['hi', 'mr']) {
    const v = dict[lang][key];
    if (v === undefined) missing[lang].push([key, where[0]]);
    else if (placeholders(v) !== placeholders(key)) badPh.push([lang, key, v, where[0]]);
  }
}

// ---- hard-coded English heuristics ----------------------------------------
const hard = [];
if (showHardcoded) {
  const attr = /\b(label|placeholder|title|subtitle|description|aria-label|hint|text|emptyText|confirmLabel)=["']([^"'{}]*[A-Za-z]{2,}[^"'{}]*)["']/g;
  const jsxText = /(?<![=-])>\s*([A-Za-z][^<>{}]*[A-Za-z.!?…:)])\s*</g; // not after => or -> (code)
  const toast = /\bpush\(\s*['"](success|error|info)['"]\s*,\s*['"`]([^'"`]*[A-Za-z]{2,})/g;
  for (const f of files) {
    if (!f.endsWith('.tsx')) continue;
    const lines = readFileSync(f, 'utf8').split('\n');
    lines.forEach((ln, i) => {
      if (/^\s*(\/\/|\*|\/\*)/.test(ln) || ln.includes('className=') && !/>[^<]*[A-Za-z]{3,}[^<]*</.test(ln.replace(/className="[^"]*"/g, ''))) {
        // skip comments and pure-styling lines
      }
      for (const m of ln.matchAll(attr)) hard.push(`${relative(root, f)}:${i + 1}  ${m[1]}="${m[2]}"`);
      for (const m of ln.replace(/className="[^"]*"/g, '').matchAll(jsxText)) {
        const t = m[1].trim();
        if (t.length > 1 && !/^(&\w+;|\d)/.test(t)) hard.push(`${relative(root, f)}:${i + 1}  >${t}<`);
      }
      for (const m of ln.matchAll(toast)) hard.push(`${relative(root, f)}:${i + 1}  push('${m[1]}', '${m[2]}')`);
    });
  }
}

// ---- report --------------------------------------------------------------
console.log(`Scanned ${files.length} files · ${keys.size} translated texts · locales: ${Object.keys(dict.hi).length} hi / ${Object.keys(dict.mr).length} mr`);
for (const lang of ['hi', 'mr']) {
  if (missing[lang].length) {
    console.log(`\n✗ Missing ${lang} (${missing[lang].length}):`);
    for (const [k, w] of missing[lang]) console.log(`  ${JSON.stringify(k)}   ← ${w}`);
  }
}
if (badPh.length) {
  console.log(`\n✗ Placeholder mismatch (${badPh.length}):`);
  for (const [lang, k, v, w] of badPh) console.log(`  [${lang}] ${JSON.stringify(k)} → ${JSON.stringify(v)}   ← ${w}`);
}
if (conflicts.length) {
  console.log(`\n✗ Same English text, different translations (${conflicts.length}) — make them match, or use a context key like 'Grade::verb':`);
  for (const [lang, k, f1, v1, f2, v2] of conflicts) console.log(`  [${lang}] ${JSON.stringify(k)}: ${f1} ${JSON.stringify(v1)}  vs  ${f2} ${JSON.stringify(v2)}`);
}
if (showHardcoded) {
  console.log(hard.length ? `\n? Possibly hard-coded English (${hard.length}) — wrap in tr() unless it is data/code:` : '\n✓ No hard-coded English found');
  for (const h of hard) console.log(`  ${h}`);
}
const failed = missing.hi.length + missing.mr.length + badPh.length + conflicts.length > 0;
if (!failed) console.log('\n✓ Every tr() text has Hindi and Marathi translations');
if (failed) process.exitCode = 1;
