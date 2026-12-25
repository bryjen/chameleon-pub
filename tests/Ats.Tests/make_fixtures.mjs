// Records what the original TypeScript returns, for the parity tests.
// Usage: node make_fixtures.mjs <path to context/ats-screener> <output dir>   (Node 26, no pnpm install needed)
import { registerHooks } from 'node:module';
import { existsSync, statSync, readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { pathToFileURL, fileURLToPath } from 'node:url';
import path from 'node:path';

const [repoArg, outArg] = process.argv.slice(2);
if (!repoArg || !outArg) {
  console.error('usage: node make_fixtures.mjs <path to context/ats-screener> <output dir>');
  process.exit(2);
}
const src = path.join(path.resolve(repoArg), 'src'); // engine/llm/client.ts needs the $app stub below
const lib = path.join(src, 'lib');
const out = path.resolve(outArg);
const asFile = (p) => [p, p + '.ts', path.join(p, 'index.ts')].find((c) => existsSync(c) && statSync(c).isFile());
registerHooks({
  resolve(spec, ctx, next) {
    if (spec === '$app/environment')
      return { url: 'data:text/javascript,export const dev=false,browser=false,building=false,version="0";', shortCircuit: true };
    let t;
    if (spec === '$engine' || spec.startsWith('$engine/')) t = path.join(lib, 'engine', spec.slice(8));
    else if (spec.startsWith('$lib/')) t = path.join(lib, spec.slice(5));
    else if (spec.startsWith('.') && ctx.parentURL) t = path.resolve(path.dirname(fileURLToPath(ctx.parentURL)), spec);
    const file = t && asFile(t);
    return file ? { url: pathToFileURL(file).href, shortCircuit: true } : next(spec, ctx);
  },
});
const load = (p) => import(pathToFileURL(path.join(src, p)).href);

mkdirSync(out, { recursive: true });
function write(group, cases) {
  const names = new Set();
  for (const c of cases) {
    if (names.has(c.name)) throw new Error(`${group}: duplicate case name ${c.name}`);
    names.add(c.name);
  }
  writeFileSync(path.join(out, `${group}.json`), JSON.stringify(cases, null, 1) + '\n');
  console.log(`${group}: ${cases.length}`);
}
/** One case per [name, input]; expect is what the source returns for it. */
const record = (group, inputs, run) => write(group, inputs.map(([name, input]) => ({ name, input, expect: run(input) })));

// ---- tokenizer ----
const { tokenize } = await load('lib/engine/nlp/tokenizer.ts');
record('tokenize', [
  ['edge punctuation', 'Senior C# / .NET, C++ dev.'],
  ['slashes and hyphens', 'CI/CD pipelines re-engineered front-end'],
  ['separators', 'a|b;c,d||ee;;ff'],
  ['brackets and quotes', '(Node.js) [React] {Go} \'R\' "C" #hashtag ++ -- ...'],
  ['stop words', 'The and OF a I we you etc via'],
  ['numbers', '3.5 10,000 $120K 40% 5+'],
  ['accented', 'Développé à Montréal — des éléments'],
  ['chinese', '负责分布式系统 with AWS 的开发'],
  ['dotted capital i', 'İstanbul TEAM İİ'],
  ['tabs and crlf', 'tab\tand\r\nnewline\vvertical\fform'],
  ['no-break space', 'non\u00a0breaking\u00a0space'],
  ['bom and nel', 'zero\ufeffwidth\u0085nel'],
  ['ideographic space', 'full\u3000width\u2009thin'],
  ['empty', ''],
  ['blank', '   \n  '],
], (s) => tokenize(s).map((t) => t.normalized));

// ---- synonyms ----
const { SYNONYM_GROUPS, getCanonical } = await load('lib/engine/nlp/synonyms.ts');
const terms = [...new Set([...SYNONYM_GROUPS.flat(), 'K8s', 'JavaScript', 'CPA', 'Node.JS', 'unknown-term', 'Ünïcode', ''])];
record('synonyms', terms.map((t) => [JSON.stringify(t), t]), getCanonical);
record('synonym-groups', [['every group, in order', null]], () => SYNONYM_GROUPS);

// ---- keyword matching ----
const { matchKeywords } = await load('lib/engine/scorer/keyword-matcher.ts');
const jobPost = readFileSync(new URL('../../src/Chameleon.Server/samples/job_desc.txt', import.meta.url), 'utf8').replace(/\r\n/g, '\n');
const keywordInputs = [
  ['exact hits', 'python and react developer', 'React, Python, Docker'],
  ['synonym hits', 'k8s js postgres', 'Kubernetes JavaScript PostgreSQL'],
  ['java in javascript', 'javascript', 'java'],
  ['sql in nosql', 'nosql', 'sql'],
  ['age in management', 'management', 'age'],
  ['two-letter terms', 'ml ai go', 'ML AI Go R UI'],
  ['dot net', 'dotnet developer', '.NET asp.net'],
  ['phrase only in the text', 'managed amazon web services, machine learning', 'amazon-web machine-learning web services'],
  ['resume has a longer term', 'typescripting microservices', 'typescript service'],
  ['resume has a shorter term', 'script', 'typescript javascript'],
  ['repeated job terms', 'c#', 'C# c# C# docker Docker'],
  ['blank job', 'x', '   '],
  ['empty job', 'x', ''],
  ['stop-word job', 'x', 'the and of'],
  ['chinese job', 'anything', '负责分布式系统的设计与开发'],
  ['empty resume', '', 'python docker'],
  ['accented', 'développeur sécurité', 'Développeur SÉCURITÉ réseau'],
  ['dotted capital i', 'İstanbul', 'istanbul İSTANBUL'],
  ['sample job post', 'Software developer. C#, .NET, JavaScript, TypeScript, React, SQL Server, PostgreSQL, Docker, Azure, CI/CD, Git, REST APIs, agile team, testing, code review.', jobPost],
];
write('keywords', ['exact', 'fuzzy', 'semantic'].flatMap((strategy) =>
  keywordInputs.map(([name, resume, job]) => ({
    name: `${strategy}, ${name}`,
    input: { resume, job, strategy },
    expect: matchKeywords(resume, job, strategy),
  }))));

// ---- dimension scorers ----
const { scoreFormatting } = await load('lib/engine/scorer/format-scorer.ts');
const { scoreSections } = await load('lib/engine/scorer/section-scorer.ts');
const { scoreExperience } = await load('lib/engine/scorer/experience-scorer.ts');
const { scoreEducation } = await load('lib/engine/scorer/education-scorer.ts');

const plain = {
  resumeText: 'Jane Doe\nExperience', resumeSkills: [], resumeSections: [], experienceBullets: [], educationText: '',
  hasMultipleColumns: false, hasTables: false, hasImages: false, pageCount: 1, wordCount: 400,
};
const specials = (n) => 'é'.repeat(n) + 'a'.repeat(100 - n);
const caps = (n, line = 'SENIOR SOFTWARE DEVELOPER AND TEAM LEAD') => Array.from({ length: n }, () => line).join('\n');
const formattingInputs = [
  ['clean', {}],
  ['columns', { hasMultipleColumns: true }],
  ['tables', { hasTables: true }],
  ['images', { hasImages: true }],
  ['two pages', { pageCount: 2 }],
  ['three pages', { pageCount: 3 }],
  ...[0, 149, 150, 299, 300, 800, 801, 1500, 1501].map((n) => [`${n} words`, { wordCount: n }]),
  ['specials at 5 percent', { resumeText: specials(5) }],
  ['specials at 6 percent', { resumeText: specials(6) }],
  ['accented french', { resumeText: 'Développé des systèmes répartis à Montréal, créé des données.' }],
  ['emoji surrogates', { resumeText: '😀😀😀 ' + 'a'.repeat(100) }],
  ['typographic dashes', { resumeText: '— – • · “x” ’' }],
  ['no-break spaces', { resumeText: 'a\u00a0b\ufeffc\u0085d' }],
  ['empty text', { resumeText: '' }],
  ['crlf text', { resumeText: caps(5).replace(/\n/g, '\r\n') }],
  ['three caps lines', { resumeText: caps(3) }],
  ['four caps lines', { resumeText: caps(4) }],
  ['caps of 30 characters', { resumeText: caps(5, 'A'.repeat(30)) }],
  ['caps of 31 characters', { resumeText: caps(5, 'A'.repeat(31)) }],
  ['caps padded to 31', { resumeText: caps(5, '    ' + 'A'.repeat(30) + '    ') }],
  ['digits only lines', { resumeText: caps(5, '1234567890 1234567890 1234567890 123') }],
  ['caps with sharp s', { resumeText: caps(5, 'STRAßE STRAßE STRAßE STRAßE STRAßE') }],
  ['caps with ligature', { resumeText: caps(5, 'OFﬁCE MANAGER AND SENIOR TEAM LEADER') }],
  ['caps with accents', { resumeText: caps(5, 'DÉVELOPPEUR PRINCIPAL ET CHEF D’ÉQUIPE') }],
  ['two bullet styles', { resumeText: '- a\n• b\n- c' }],
  ['three bullet styles', { resumeText: '- a\n• b\n* c' }],
  ['all bullet styles', { resumeText: '  - a\n• b\n* c\n· d\n▪ e\n► f\n➤ g\n○ h\n● i\n-no space\n' }],
  ['everything at once', {
    hasMultipleColumns: true, hasTables: true, hasImages: true, pageCount: 4, wordCount: 20,
    resumeText: caps(4) + '\n- a\n• b\n* c\n' + 'é'.repeat(80),
  }],
];
write('formatting', [0.9, 0.35, 1].flatMap((strictness) => formattingInputs.map(([name, over]) => {
  const input = { ...plain, ...over };
  return { name: `${name} at ${strictness}`, input: { input, strictness }, expect: scoreFormatting(input, strictness) };
})));

record('sections', [
  ['none', { present: [], required: ['contact', 'experience'] }],
  ['one of three', { present: ['contact'], required: ['contact', 'experience', 'education'] }],
  ['two of three', { present: ['education', 'contact'], required: ['contact', 'experience', 'education'] }],
  ['all', { present: ['contact', 'experience', 'education', 'skills'], required: ['contact', 'experience', 'education', 'skills'] }],
  ['mixed case', { present: ['Contact', 'EXPERIENCE'], required: ['contact', 'Experience'] }],
  ['nothing required', { present: ['contact'], required: [] }],
  ['one of eight', { present: ['a'], required: ['a', 'b', 'c', 'd', 'e', 'f', 'g', 'h'] }],
], ({ present, required }) => scoreSections(present, required));

const verbs = ('achieved accelerated administered advanced analyzed architected automated built centralized championed collaborated '
  + 'conceptualized consolidated contributed converted coordinated created decreased delivered designed developed directed drove '
  + 'eliminated enabled engineered established exceeded executed expanded facilitated founded generated grew headed identified '
  + 'implemented improved increased influenced initiated innovated integrated introduced launched led leveraged managed maximized '
  + 'mentored migrated modernized negotiated operated optimized orchestrated organized outperformed overhauled oversaw pioneered '
  + 'planned presented prioritized produced programmed proposed published raised recommended redesigned reduced refactored reformed '
  + 're-engineered reorganized replaced researched resolved restructured revamped revolutionized scaled secured simplified '
  + 'spearheaded standardized streamlined strengthened supervised surpassed synchronized trained transformed translated unified upgraded').split(' ');
const bulletsOf = (quantified, verbed, total) => Array.from({ length: total }, (_, i) =>
  `${i < verbed ? 'Built' : 'Worked on'} a thing${i < quantified ? ' for 40% more' : ''}`);
record('experience', [
  ...verbs.map((v) => [`verb ${v}`, [`${v[0].toUpperCase()}${v.slice(1)}, things`]]),
  ...[
    'grew 30%', 'grew 30 %', 'saved $1,200', 'saved $', 'a 3x gain', 'ran it 4 Times', 'for 10+ Users', 'for 2 customers', 'led 5 team',
    'shipped 3 projects', 'ran 2 Services', 'built 1 system', 'top 5 entry', 'ranked #1', 'First 3 hires', 'took 2 weeks', 'saved 5hours',
    'over 2 years', 'served 100,000', 'raised 5 million', 'got 10k', 'got 10 K users', 'got 10kg', 'cost 2 b', 'cost 2 bb',
    'used Python 3 services', 'stored files in S3 buckets', 'studied for 2 years', 'no numbers here', 'full-width ５０% gain',
    'arabic-indic ٥٠% gain', 'got 10ké', 'got 10 mé', 'é10k kept',
  ].map((b) => [`pattern ${b}`, [b]]),
  ...[1, 2, 3, 4, 5, 7, 8, 9].map((n) => [`${n} bullets`, bulletsOf(n, n, n)]),
  ['nothing quantified of five', bulletsOf(0, 0, 5)],
  ['quantified at 0.2', bulletsOf(1, 0, 5)],
  ['quantified at 0.4', bulletsOf(2, 0, 5)],
  ['verbs at 0.7', bulletsOf(0, 7, 10)],
  ['both just under', bulletsOf(1, 6, 10)],
  ['one third', bulletsOf(1, 2, 3)],
  ['bold opening', ['**Built** a thing', '  **Led** 3 teams']],
  ['leading space and punctuation', ['   "Improved" things', '- Designed it', '• Led it', 're-engineered it']],
  ['blank bullets', ['', '   ']],
  ['dotted capital i', ['İmproved things']],
  ['tab and no-break space', ['Built\tthings', 'Led\u00a0people', '\ufeffManaged\u0085all']],
  ['empty', []],
], scoreExperience);

record('education', [
  ...['phd', 'ph.d', 'doctor', 'doctorate', 'master', "master's", 'mba', 'ms', 'm.s', 'ma', 'm.a', 'm.b.a', 'bachelor', "bachelor's",
    'bs', 'b.s', 'ba', 'b.a', 'b.eng', 'associate', "associate's", 'as', 'a.s', 'aa', 'a.a', 'diploma', 'certificate', 'certification']
    .map((k) => [`degree ${k}`, k]),
  ...[
    '', '   \n ', 'nothing here', 'PhD and BSc', 'Studied mathematics at Springfield College 2020', 'Diploma, Dawson College 2021',
    'BSc Computer Science, MIT 2024',
    'McGill University', 'mcgill university', 'MIT', 'class of 1999', 'class of 2099', 'year 3024', 'x2024', 'é2024é',
    'Studied in France', 'studied in france', 'Master of Arts', 'applied Physics', 'DESIGN school',
    'GPA 3.85/4.0', 'gpa: 3.5', 'GPA: 3.49', 'GPA 3.0', 'GPA 2.9', 'GPA: 4.00', 'GPA: 3', '3.7 / 4', '4.0/4', 'version 3.11 4',
    'agpa 3.9', 'GPA 9.75', 'Cum Laude', 'magna cum laude', 'summa cum laude', "Dean's List", 'deans list', 'dean list',
    'with honor', 'Honors', 'honours', 'with distinction', 'indistinct', 'éhonorsé',
  ].map((t) => [JSON.stringify(t), t]),
], scoreEducation);

// ---- profiles and the rule scorer ----
const { ALL_PROFILES } = await load('lib/engine/scorer/profiles/index.ts');
const { scoreResume } = await load('lib/engine/scorer/engine.ts');
const { canonicalSystem } = await load('lib/engine/scorer/system-name.ts');

const jane = {
  resumeText: 'Jane Doe\njane@example.com\nExperience\nSoftware Engineer\n- Built 3 services in C# used by 10,000 users\nEducation\nBS Computer Science, Example University, 2024\nSkills\nC#, AWS, K8s',
  resumeSkills: ['C#', 'AWS', 'K8s'], resumeSections: ['contact', 'experience', 'education', 'skills'],
  experienceBullets: ['Built 3 services in C# used by 10,000 users'], educationText: 'BS Computer Science, Example University, 2024',
  hasMultipleColumns: false, hasTables: false, hasImages: false, pageCount: 1, wordCount: 30,
  jobDescription: 'We are looking for a software engineer. Required: C#, Amazon Web Services, Kubernetes.',
};
const all4 = ['contact', 'experience', 'education', 'skills'];
const skillsOf = (n) => Array.from({ length: n }, (_, i) => `skill${i}`);
const sized = (length) => 'b'.repeat(length);

const quirkInputs = [
  ['workday-header-format', 'three unknown headers', { resumeSections: ['unknown', 'unknown', 'unknown'] }],
  ['workday-header-format', 'two unknown headers', { resumeSections: ['unknown', 'unknown', 'Unknown'] }],
  ['workday-page-limit', 'three pages', { pageCount: 3 }],
  ['workday-page-limit', 'two pages', { pageCount: 2 }],
  ['taleo-keyword-density', 'four skills with a job', { resumeSkills: skillsOf(4) }],
  ['taleo-keyword-density', 'five skills with a job', { resumeSkills: skillsOf(5) }],
  ['taleo-keyword-density', 'no job', { resumeSkills: [], jobDescription: undefined }],
  ['taleo-keyword-density', 'empty job', { resumeSkills: [], jobDescription: '' }],
  ['taleo-keyword-density', 'whitespace job', { resumeSkills: [], jobDescription: '   ' }],
  ['taleo-section-headers', 'two missing', { resumeSections: ['contact', 'experience'] }],
  ['taleo-section-headers', 'one missing', { resumeSections: ['contact', 'experience', 'education'] }],
  ['taleo-section-headers', 'capitalised', { resumeSections: ['Contact', 'Experience', 'education', 'skills'] }],
  ['icims-skills-taxonomy', 'ten skills', { resumeSkills: skillsOf(10) }],
  ['icims-skills-taxonomy', 'nine skills', { resumeSkills: skillsOf(9) }],
  ['greenhouse-quantification', 'two of five', { experienceBullets: ['up 5%', 'saved $5', 'a', 'b', 'c'] }],
  ['greenhouse-quantification', 'one of five', { experienceBullets: ['a 3 X gain', 'b', 'c', 'd', 'e'] }],
  ['greenhouse-quantification', 'times', { experienceBullets: ['ran 4times'] }],
  ['greenhouse-quantification', 'users do not count', { experienceBullets: ['for 10 users'] }],
  ['greenhouse-quantification', 'no bullets', { experienceBullets: [] }],
  ['greenhouse-projects', 'projects', { resumeSections: ['projects'] }],
  ['greenhouse-projects', 'no projects', { resumeSections: ['Projects'] }],
  ...[[59], [60], [150], [151], [59, 60], [59, 61], []].map((l) =>
    ['lever-narrative', `lengths ${l.join(' and ') || 'none'}`, { experienceBullets: l.map(sized) }]),
  ['lever-summary', 'summary', { resumeSections: ['summary'] }],
  ['lever-summary', 'no summary', { resumeSections: all4 }],
  ['sf-structured-data', 'no dates', { resumeText: 'no years 1899 2100 x2024' }],
  ['sf-structured-data', 'dates, no bullets', { resumeText: 'since 2024', experienceBullets: [] }],
  ['sf-structured-data', 'dates and bullets', { resumeText: 'since 1999' }],
  ['sf-structured-data', 'accented boundary', { resumeText: 'é2024é', experienceBullets: [] }],
  ['sf-section-structure', 'all present', { resumeSections: all4 }],
  ['sf-section-structure', 'one missing', { resumeSections: ['contact', 'experience', 'education'] }],
  ['sf-section-structure', 'all missing', { resumeSections: [] }],
];
const profileOf = (id) => ALL_PROFILES.find((p) => p.quirks.some((q) => q.id === id));
write('quirks', quirkInputs.map(([id, name, over]) => {
  const input = JSON.parse(JSON.stringify({ ...jane, ...over }));
  const profile = profileOf(id);
  return { name: `${id}, ${name}`, input: { profile: profile.name, id, input }, expect: profile.quirks.find((q) => q.id === id).check(input) };
}));

const blank = {
  resumeText: '', resumeSkills: [], resumeSections: [], experienceBullets: [], educationText: '',
  hasMultipleColumns: false, hasTables: false, hasImages: false, pageCount: 1, wordCount: 0,
};
const strongBullets = [
  'Developed a payments API serving 20,000 users with 99% uptime and 3x lower latency across regions',
  'Led 5 team members to ship 4 products in 6 months, saving $120,000 a year for the company overall',
  'Reduced build time by 40% by migrating 12 services to containers with a shared pipeline for all',
  'Automated reporting for 30 clients, saving 15 hours per week of manual work for the support staff',
  'Designed the data model behind the top 3 features requested by customers in the last two quarters',
];
const resumes = [
  ['jane', jane],
  ['jane without a job', { ...jane, jobDescription: undefined }],
  ['jane with a blank job', { ...jane, jobDescription: '  ' }],
  ['nothing at all', blank],
  ['nothing but a job', { ...blank, jobDescription: 'Python developer with Docker' }],
  ['no experience or education', { ...jane, experienceBullets: [], educationText: '', resumeSections: ['contact', 'skills'] }],
  ['projects only', { ...jane, experienceBullets: [], resumeSections: ['contact', 'education', 'skills', 'projects'] }],
  ['three pages', { ...jane, pageCount: 3, wordCount: 1600 }],
  ['bad layout', { ...jane, hasMultipleColumns: true, hasTables: true, hasImages: true, pageCount: 4 }],
  ['bad layout, strong content', { ...jane, hasMultipleColumns: true, hasTables: true, hasImages: true, experienceBullets: strongBullets }],
  ['strong', { ...jane, experienceBullets: strongBullets, resumeSkills: skillsOf(12), wordCount: 450,
    resumeSections: [...all4, 'projects', 'summary'] }],
  ['strong, no job', { ...jane, experienceBullets: strongBullets, resumeSkills: skillsOf(12), wordCount: 450, jobDescription: undefined }],
  ['eight weak bullets', { ...jane, experienceBullets: Array.from({ length: 8 }, () => 'Helped with things') }],
  ['no skills', { ...jane, resumeSkills: [] }],
  ['no dates', { ...jane, resumeText: 'Jane Doe\nExperience', educationText: 'BS Computer Science' }],
  ['unknown headers', { ...jane, resumeSections: ['unknown', 'unknown', 'unknown'] }],
  ['job fully met', { ...jane, jobDescription: 'C# AWS K8s software engineer' }],
  ['job not met', { ...jane, jobDescription: 'Cobol mainframe actuary underwriting' }],
  ['synonym job', { ...jane, jobDescription: 'csharp kubernetes amazon web services' }],
  ['sample job post', { ...jane, experienceBullets: strongBullets, jobDescription: jobPost }],
  ['missing everything exact', { ...blank, resumeText: 'x', jobDescription: 'alpha beta gamma delta epsilon zeta eta' }],
];

// The plan asks for totals that fall exactly between two integers: search small variations for some.
const rawTotals = (input) => scoreResume(input).map((r) => {
  const p = ALL_PROFILES.find((x) => x.name === r.system), b = r.breakdown, w = p.weights;
  const q = b.experience.totalBullets ? Math.round((b.experience.quantifiedBullets / b.experience.totalBullets) * 100) : 0;
  const weighted = b.formatting.score * w.formatting + b.keywordMatch.score * w.keywordMatch + b.sections.score * w.sectionCompleteness
    + b.experience.score * w.experienceRelevance + b.education.score * w.educationMatch + q * w.quantification;
  return weighted - p.quirks.reduce((sum, quirk) => sum + (quirk.check(input)?.penalty ?? 0), 0);
});
const halves = [];
const seenSystems = new Set();
search: for (let terms = 1; terms <= 12; terms++)
  for (let hit = 0; hit <= terms; hit++)
    for (let quantified = 0; quantified <= 5; quantified++)
      for (const sections of [all4, ['experience'], []])
        for (const educationText of ['', 'BS', 'BS Computer Science, Example University, 2024']) {
          const words = Array.from({ length: terms }, (_, i) => `term${i}`);
          const input = { ...blank, resumeText: 'Doe ' + words.slice(0, hit).join(' '), wordCount: 400, jobDescription: words.join(' '),
            resumeSections: sections, educationText,
            experienceBullets: Array.from({ length: 5 }, (_, i) => (i < quantified ? 'Built 40% more' : 'Did things')) };
          const found = rawTotals(input).map((t, i) => [ALL_PROFILES[i].name, t]).filter(([, t]) => Math.abs(t - Math.floor(t) - 0.5) < 1e-9);
          if (found.some(([system]) => !seenSystems.has(system))) {
            found.forEach(([system]) => seenSystems.add(system));
            halves.push([`half for ${found.map(([s]) => s).join(' and ')}`, input]);
            if (seenSystems.size === 6) break search;
          }
        }
console.log('systems with a .5 total:', [...seenSystems].join(', '));
record('score', [...resumes, ...halves].map(([name, input]) => [name, JSON.parse(JSON.stringify(input))]), scoreResume);

record('system-name', ['Workday', 'Taleo', 'iCIMS', 'Greenhouse', 'Lever', 'SuccessFactors', 'SAP SuccessFactors', 'Oracle Taleo',
  'ICIMS', 'Lever (Employ Inc.)', 'Work day', 'greenhouse software', 'Success-Factors', 'Workday/Taleo', 'Taleo and Workday',
  'İCIMS', 'BambooHR', ''].map((n) => [JSON.stringify(n), n]), canonicalSystem);

// ---- redaction ----
const { SKILLS_TAXONOMY } = await load('lib/engine/nlp/index.ts');
const { redactContactDetails } = await load('routes/api/analyze/redact.ts');
const { headlineName } = await load('routes/api/analyze/headline-name.ts');
const { extractName } = await load('lib/engine/parser/contact-extractor.ts');

record('taxonomy', [['every domain and skill, in order', null]], () => SKILLS_TAXONOMY.map((c) => [c.domain, c.skills]));

// the resume and every input of tests/unit/api/redact.test.ts
const sourceResume = `Jordan Avery Whitfield
jordan.whitfield.dev@example.com | (416) 555-0142 | linkedin.com/in/jordan-whitfield | https://github.com/jwhitfield | Toronto, ON

EXPERIENCE
Senior Software Engineer, Northwind Payments, Jan 2021 - Present
- Cut p99 latency 38% across 10M+ requests/day, saving $1,200,000 over 2019-2021
- Shipped C++17 (2019-2021) and Python 3.12 services; GPA 3.8/4.0

REFERENCES
Jane Doe, jane.doe@corp.example.org, +44 20 7946 0958

Jordan Avery Whitfield - page 2`;
const REST = '\nEXPERIENCE\n- Built things';
const firstLines = ['José García', 'Zoë Müller', 'Nguyễn Văn An', 'Иван Петров', '王伟', 'Jane O’Brien', 'Jane Doe, PhD',
  'Jane Doe, MBA, CPA', 'Dr. Søren Ångström, M.D.', 'Jane Doe (She/Her)', 'Jane Doe | Toronto, ON', 'Jane Doe | Software Engineer',
  'JANE DOE | SOFTWARE ENGINEER', 'Jane Doe ● Berlin', 'Jane Doe – jane@x.com'];
const leftAlone = ['Registered Nurse | BLS, ACLS', 'Machine Learning, Python, SQL', 'Data Science | Python | SQL', 'Tech Lead | Acme',
  'Staff Accountant (CPA)', 'San Francisco - CA', 'Thunder Bay - ON P7B 1A1', 'Silver Spring, MD', 'Senior Software Engineer',
  'Curriculum Vitae', 'Core Competencies | Leadership', 'Développeur Web | Paris', 'Northwind Traders | Jan 2021 - Present', '个人简历',
  'Compétences Techniques', 'Jane | Toronto, ON'];
const skillLines = SKILLS_TAXONOMY.flatMap((c) => c.skills).map((s) => `${s.replace(/\b[a-z]/g, (c) => c.toUpperCase())} | Acme`);
const redactInputs = [
  sourceResume,
  ...['416-555-0142', '416.555.0142', '4165550142', '+1 416 555 0142', '1 (416) 555-0142'].map((p) => `call ${p} today`),
  'x\nwww.janedoe.com/cv | janedoe.dev | ASP.NET',
  ...['linkedin.com/in/jos%C3%A9-garc%C3%ADa-12345/', 'https://www.linkedin.com/in/josé-garcía', 'linkedin.com/mwlite/in/jane-doe',
    'linkedin.com/pub/jane-doe', 'josé@garcía.com', 'j.müller@straße.de'].map((a) => `EXPERIENCE\n${a} | Berlin`),
  'EXPERIENCE\n熟悉Python请联系zhang@qq.com谢谢',
  'EXPERIENCE\n作品github.com/zhangwei包含三个项目',
  'Software Engineer\nPriya Raman\npriya@example.com\n\nEXPERIENCE\n- built things',
  'EXPERIENCE\n- Led a team of 5 from 2018 to 2022\n\nSKILLS\nGo, SQL',
  ...firstLines.map((l) => `${l}\n${REST}`),
  ...leftAlone.map((l) => `${l}\nMaria Lopez\n${REST}`),
  ...skillLines.map((l) => `${l}\n${REST}`),
  ...[['Court Reporter | Boston', 'maria.lopez@gmail.com'], ['Mail Carrier | Boston', 'maria.lopez@gmail.com'],
    ['Jürgen Müller | Berlin', 'j.mueller@web.de'], ['Jane Doe | Berlin', 'LinkedIn.com/in/janedoe'], ['Jane Doe, LCSW', 'jdoe@gmail.com'],
    ['Jane Doe, PhD', 'sunny99@gmail.com']].map(([l, a]) => `${l}\n${a}\n${REST}`),
  `Software Engineer\nJosé García\n${REST}`,
  `Software Engineer\nAcme Rockets | Toronto\n${REST}`,
  `José García, PhD\n${REST}\nJosé García - page 2`,
  // beyond the source's tests
  'é×jane@x.com÷and ×bob@y.org×',
  'C++17 +44 20 7946 0958, +1.416.555.0142, +123, 2019-2021, 2019 - 2021, 01/2020 - 03/2022, id 123456789012345',
  'Ada Lovelace\r\nada@analytical.org\r\nEXPERIENCE\r\n- Ada Lovelace wrote notes\r\n',
  '\n\n   \uFEFF Grace Brewster Hopper  \ngrace@navy.mil',
  'İlker Yılmaz | İstanbul\nilker@x.com',
  'Jane Doe\tToronto\n' + REST,
  'see (https://example.com/a) and WWW.EXAMPLE.COM>next and awww.no',
  '', '   \n  ',
];
record('redact', redactInputs.map((t, i) => [`${i} ${JSON.stringify(t.slice(0, 50))}`, t]), redactContactDetails);

const lines = [...firstLines, ...leftAlone, 'Prof. Ada Lovelace', 'Mr John Smith Jr. III', 'Ludwig van Beethoven', 'Jane van der Berg | Oslo',
  'Maria de la Cruz, RN, BSN', 'John Smith shrm-scp', 'TORONTO ON M5V 2T6', 'Austin TX 78701', 'Jane Doe 2019', 'Jane Doe (416) 555-0142',
  'Jane Doe jane@x.com', 'Jane Doe www.jane.dev', 'Jane Doe - Berlin', 'Jane Doe-Berlin', 'jane doe', 'JANE', 'Anne Marie Louise Van Damme Smith',
  'Bartholomew Maximillian Featherstonehaugh Cholmondeley', 'Mary-Jane O\'Neil', 'J. R. R. Tolkien', '王小明', '王 明', '欧阳娜娜', '李经理',
  '王府井市', '\u674e\u{20000}', 'Jose\u0301 Garci\u0301a', 'Jane Doe, Machine Learning', 'Jane Doe [Contract]', 'Innovation Station',
  'Acme Solutions', 'Jane Doe; Berlin', 'Jane Doe • they/them', 'Jane Doe · ◦ ∙ ⋅ ■ ▪ ◆', '', '   '];
write('headline', lines.flatMap((line, i) => [['', false], [' jdoe jane.doe maria', false], [' zzz', false], ['', true]].map(([handles, detailsOnly], j) => ({
  name: `${i}.${j} ${JSON.stringify(line)}`,
  input: { line, handles, detailsOnly },
  expect: headlineName(line, handles, detailsOnly),
}))));

record('extract-name', [
  ['first line', ['Jane Doe', 'x']],
  ['after blanks', ['', '  ', 'Mary-Jane O\'Neil Jr.']],
  ['sixth line is too far', ['1', '2', '3', '4', '5', 'Jane Doe']],
  ['one word', ['Jane']],
  ['six words', ['a b c d e f']],
  ['too long', ['Aaaaaaaaaaaaaaaaaaaaaaaaaaaaa Bbbbbbbbbbbbbbbbbbbbbbbbbbbbb']],
  ['email line skipped', ['jane doe@x.com', 'Real Name']],
  ['phone line skipped', ['Jane 555-0142', 'Real Name']],
  ['url skipped', ['see http://x', 'Real Name']],
  ['github skipped', ['My GitHub', 'Real Name']],
  ['accented is not ascii', ['José García', 'Real Name']],
  ['crlf', ['Jane Doe\r']],
  ['nothing', []],
], extractName);

// ---- prompt ----
const { buildFullScoringPrompt } = await load('lib/engine/llm/prompts.ts');
const long = (word, length) => (word + ' ').repeat(Math.ceil(length / (word.length + 1))).slice(0, length);
record('prompt', [
  ['with a job', { resume: jane.resumeText, job: jane.jobDescription }],
  ['without a job', { resume: jane.resumeText }],
  ['empty job', { resume: jane.resumeText, job: '' }],
  ['whitespace job', { resume: jane.resumeText, job: '   ' }],
  ['long resume and job', { resume: long('resume', 7000) + 'END', job: long('job', 5000) + 'END' }],
  ['exactly at the limits', { resume: 'r'.repeat(6000), job: 'j'.repeat(4000) }],
  ['text that looks like a placeholder', { resume: '@@JOB_SECTION@@ ${x} $1 $$', job: '@@RESUME@@ $& {0}' }],
], ({ resume, job }) => buildFullScoringPrompt(resume, job));

// ---- reading the model's reply ----
const { scoreLLM } = await load('lib/engine/llm/client.ts');
const complete = {
  system: 'Workday', vendor: 'Workday Inc.', overallScore: 75, passesFilter: true,
  breakdown: {
    formatting: { score: 80, issues: ['a'], details: ['b'] },
    keywordMatch: { score: 70, matched: ['C#'], missing: ['Go'], synonymMatched: ['k8s'] },
    sections: { score: 85, present: ['experience'], missing: ['summary'] },
    experience: { score: 75, quantifiedBullets: 5, totalBullets: 10, actionVerbCount: 7, highlights: ['x'] },
    education: { score: 90, notes: ['y'] },
  },
  suggestions: [{ summary: 's', details: ['d1', 'd2'], impact: 'critical', platforms: ['Workday'] }],
};
const scored = (overallScore) => ({ overallScore, passesFilter: overallScore });
const replies = [
  ['complete', [complete]],
  ['empty object', [{}]],
  ['two systems', [complete, { system: 'Oracle Taleo' }]],
  ['nulls', [{ system: null, vendor: null, overallScore: null, passesFilter: null, breakdown: null, suggestions: null }]],
  ['breakdown of the wrong kind', [{ breakdown: 'none' }]],
  ['dimensions of the wrong kind', [{ breakdown: { formatting: 5, keywordMatch: [], sections: 'x', experience: true, education: null } }]],
  ['not an object', [7]],
  ...['75.5', '  42  ', '', '0x1A', '0b11', '0o17', '1e2', '12abc', '1_000', '.5', '5.', '+7', '-3', 'Infinity', '-Infinity', 'NaN', 'false', '0']
    .map((s) => [`score as the string ${JSON.stringify(s)}`, [scored(s)]]),
  ...[-5, 150, 74.5, 74.4999, 0, 100, 1e300, true, false, [], [5], ['6'], [1, 2], [null], {}]
    .map((v) => [`score ${JSON.stringify(v)}`, [scored(v)]]),
  ...[5, true, {}, ['a', null, 2, ['b', 'c']], '', 'SAP SuccessFactors', 'Lever (Employ)', 'Unheard Of']
    .map((v) => [`system ${JSON.stringify(v)}`, [{ system: v, vendor: v }]]),
  ['number formats as names', [{ system: 1.5, vendor: 1e21 }]],
  ['lists with other things in them', [{ breakdown: {
    formatting: { issues: ['a', 1, null, true, { b: 2 }, 'c'], details: 'not a list' },
    keywordMatch: { matched: {}, missing: null, synonymMatched: [['a']] },
    experience: { quantifiedBullets: '3', totalBullets: null, actionVerbCount: 'many', highlights: [1] },
  } }]],
  ['suggestions of every kind', [{ suggestions: ['plain', '', 3, null, true, ['x'], {}, { details: ['no summary'] },
    { summary: null }, { summary: 4, impact: 'urgent' }, { summary: { a: 1 }, impact: 'LOW' }, { summary: 'ok', impact: 'low', details: 'x', platforms: [1, 'Lever'] },
    { summary: 'h', impact: 'high' }, { summary: 'm', impact: 'medium' }] }]],
  ['suggestions not a list', [{ suggestions: 'do better' }]],
];
const normalised = [];
for (const [name, results] of replies) {
  globalThis.fetch = async () => new Response(JSON.stringify({ results }), { status: 200, headers: { 'content-type': 'application/json' } });
  const reply = await scoreLLM('resume', 'job');
  if (reply.status !== 'ok') throw new Error(`normalise ${name}: ${reply.status}`);
  normalised.push({ name, input: results, expect: reply.results });
}
write('normalise', normalised);

// extractJSON is not exported: take the function's own text from the route and drop its two type annotations
const route = readFileSync(path.join(src, 'routes/api/analyze/+server.ts'), 'utf8').replace(/\r\n/g, '\n');
const [, fnBody] = route.match(/function extractJSON\(raw: string\): unknown (\{\n[\s\S]*?\n\})\n/);
const extractJSON = new Function('raw', fnBody.slice(1, -1));
record('extract-json', [
  ['plain', '{"results":[1]}'],
  ['padded', '  \n {"a":1} \n\n'],
  ['byte order mark', '\ufeff{"a":1}'],
  ['fenced', '```json\n{"a":1}\n```'],
  ['fenced without a language', '```\n{"a":1}\n```'],
  ['fence on one line', '```json{"a":1}```'],
  ['prose around', 'Here you go:\n{"a":{"b":"}"}}\nHope that helps.'],
  ['two objects', 'a {"b":1} c {"d":2}'],
  ['fence inside a string', '{"a":"```json x```"}'],
  ['broken', '{"a":'],
  ['only a brace', '{'],
  ['braces reversed', '} {'],
  ['trailing comma', '{"a":1,}'],
  ['comment', '{"a":1 /* no */}'],
  ['repeated key', '{"a":1,"a":2,"b":{"c":1,"c":[3]}}'],
  ['unicode', '{"a":"é 漢 \\u00e9 \\ud83d\\ude00"}'],
  ['null', 'null'],
  ['number', '5'],
  ['array', '[1,"two",true,null,{}]'],
  ['string', '"text"'],
  ['empty', ''],
  ['nothing like JSON', 'I cannot help with that.'],
], extractJSON);
