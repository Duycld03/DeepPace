import {
  createHighlighterCore,
  type HighlighterCore,
  type LanguageRegistration,
  type ThemeRegistrationRaw
} from 'shiki/core'
import { createJavaScriptRegexEngine } from 'shiki/engine/javascript'

export const CODE_THEME = 'vitesse-dark'
export const CODE_THEME_LIGHT = 'vitesse-light'

export const SUPPORTED_LANGS = [
  'csharp',
  'typescript',
  'javascript',
  'sql',
  'json',
  'vue',
  'bash',
  'html',
  'css',
  'yaml',
  'rust',
  'go',
  'python',
  'markdown',
  'dockerfile',
  'diff',
  'nginx',
  'powershell',
  'xml',
  'proto',
  'razor',
  'text'
]

type LangLoader = () => Promise<{ default: LanguageRegistration | LanguageRegistration[] }>

const LANGUAGE_LOADERS: Record<string, LangLoader> = {
  csharp: () => import('@shikijs/langs/csharp'),
  typescript: () => import('@shikijs/langs/typescript'),
  javascript: () => import('@shikijs/langs/javascript'),
  sql: () => import('@shikijs/langs/sql'),
  json: () => import('@shikijs/langs/json'),
  vue: () => import('@shikijs/langs/vue'),
  bash: () => import('@shikijs/langs/bash'),
  html: () => import('@shikijs/langs/html'),
  css: () => import('@shikijs/langs/css'),
  yaml: () => import('@shikijs/langs/yaml'),
  rust: () => import('@shikijs/langs/rust'),
  go: () => import('@shikijs/langs/go'),
  python: () => import('@shikijs/langs/python'),
  markdown: () => import('@shikijs/langs/markdown'),
  dockerfile: () => import('@shikijs/langs/dockerfile'),
  diff: () => import('@shikijs/langs/diff'),
  nginx: () => import('@shikijs/langs/nginx'),
  powershell: () => import('@shikijs/langs/powershell'),
  xml: () => import('@shikijs/langs/xml'),
  proto: () => import('@shikijs/langs/proto'),
  razor: () => import('@shikijs/langs/razor')
}

let highlighterInstance: HighlighterCore | null = null
let highlighterPromise: Promise<HighlighterCore> | null = null
const loadedLangs = new Set<string>(['text'])
const pendingLangLoads = new Map<string, Promise<void>>()

export function getHighlighterSync(): HighlighterCore | null {
  return highlighterInstance
}

export function isLanguageLoaded(lang: string): boolean {
  const normalized = normalizeLanguage(lang)
  return normalized === 'text' || loadedLangs.has(normalized)
}

export function getShikiHighlighter(): Promise<HighlighterCore> {
  if (highlighterInstance) return Promise.resolve(highlighterInstance)
  if (!highlighterPromise) {
    highlighterPromise = Promise.all([
      import('@shikijs/themes/vitesse-dark'),
      import('@shikijs/themes/vitesse-light')
    ]).then(([darkTheme, lightTheme]) => {
      return createHighlighterCore({
        themes: [
          darkTheme.default as ThemeRegistrationRaw,
          lightTheme.default as ThemeRegistrationRaw
        ],
        langs: [],
        engine: createJavaScriptRegexEngine({ forgiving: true })
      })
    }).then((hl) => {
      highlighterInstance = hl
      return hl
    })
  }
  return highlighterPromise
}

export async function ensureShikiLanguage(lang: string): Promise<boolean> {
  const normalized = normalizeLanguage(lang)
  if (!normalized || normalized === 'text' || normalized === 'plaintext') {
    return true
  }
  if (loadedLangs.has(normalized)) {
    return true
  }
  const loader = LANGUAGE_LOADERS[normalized]
  if (!loader) {
    return false
  }

  let pending = pendingLangLoads.get(normalized)
  if (!pending) {
    pending = (async () => {
      const [hl, mod] = await Promise.all([getShikiHighlighter(), loader()])
      const regs = Array.isArray(mod.default) ? mod.default : [mod.default]
      await hl.loadLanguage(...regs)
      loadedLangs.add(normalized)
    })().finally(() => {
      pendingLangLoads.delete(normalized)
    })
    pendingLangLoads.set(normalized, pending)
  }

  await pending
  return loadedLangs.has(normalized)
}

export async function loadAllShikiLanguages(): Promise<void> {
  await Promise.all(Object.keys(LANGUAGE_LOADERS).map(lang => ensureShikiLanguage(lang)))
}

export function normalizeLanguage(lang?: string): string {
  if (!lang) return ''
  const l = lang.toLowerCase().trim()
  const aliases: Record<string, string> = {
    ts: 'typescript',
    typescript: 'typescript',
    tsx: 'typescript',
    js: 'javascript',
    javascript: 'javascript',
    jsx: 'javascript',
    cs: 'csharp',
    csharp: 'csharp',
    'c#': 'csharp',
    dotnet: 'csharp',
    dotnet10: 'csharp',
    aspnet: 'csharp',
    efcore: 'csharp',
    linq: 'csharp',
    py: 'python',
    python: 'python',
    sql: 'sql',
    psql: 'sql',
    postgres: 'sql',
    postgresql: 'sql',
    'postgres-sql': 'sql',
    'postgresql-sql': 'sql',
    't-sql': 'sql',
    plpgsql: 'sql',
    sh: 'bash',
    bash: 'bash',
    shell: 'bash',
    zsh: 'bash',
    json: 'json',
    yaml: 'yaml',
    yml: 'yaml',
    html: 'html',
    css: 'css',
    scss: 'css',
    rust: 'rust',
    rs: 'rust',
    cargo: 'rust',
    go: 'go',
    golang: 'go',
    vue: 'vue',
    vue3: 'vue',
    docker: 'dockerfile',
    dockerfile: 'dockerfile',
    md: 'markdown',
    markdown: 'markdown',
    txt: 'text',
    text: 'text',
    plaintext: 'text',
    plain: 'text',
    output: 'text',
    console: 'text',
    terminal: 'text',
    log: 'text',
    logs: 'text',
    none: 'text',
    diff: 'diff',
    patch: 'diff',
    nginx: 'nginx',
    conf: 'nginx',
    powershell: 'powershell',
    ps: 'powershell',
    pwsh: 'powershell',
    xml: 'xml',
    svg: 'xml',
    proto: 'proto',
    protobuf: 'proto',
    razor: 'razor',
    blazor: 'razor',
    cshtml: 'razor'
  }
  return aliases[l] || l
}

export function formatLanguageLabel(lang: string): string {
  const normalized = normalizeLanguage(lang)
  switch (normalized) {
    case 'text':
    case 'plaintext':
      return 'Output'
    case 'sql':
      return 'PostgreSQL / SQL'
    case 'csharp':
      return 'C# / .NET 10'
    case 'typescript':
      return 'TypeScript'
    case 'javascript':
      return 'JavaScript'
    case 'vue':
      return 'Vue 3 / SFC'
    case 'rust':
      return 'Rust'
    case 'go':
      return 'Go / Golang'
    case 'proto':
    case 'protobuf':
      return 'Protobuf'
    case 'razor':
    case 'blazor':
      return 'Razor / Blazor'
    case 'python':
      return 'Python'
    case 'bash':
    case 'sh':
      return 'Bash / Shell'
    case 'json':
      return 'JSON'
    case 'html':
      return 'HTML'
    case 'css':
      return 'CSS'
    case 'yaml':
      return 'YAML'
    case 'markdown':
      return 'Markdown'
    case 'dockerfile':
      return 'Dockerfile'
    case 'diff':
      return 'Diff'
    case 'nginx':
      return 'Nginx'
    case 'powershell':
      return 'PowerShell'
    case 'xml':
      return 'XML'
    default:
      return (normalized || 'code').toUpperCase()
  }
}

export function detectCodeLanguage(
  code: string,
  fallbackLang?: string,
  tags?: string[]
): string {
  const normalizedFallback = normalizeLanguage(fallbackLang)
  if (
    normalizedFallback &&
    normalizedFallback !== 'auto' &&
    SUPPORTED_LANGS.includes(normalizedFallback)
  ) {
    return normalizedFallback
  }

  const trimmed = (code || '').trim()

  // 1. Language Tags Matching
  if (tags && tags.length > 0) {
    for (const tag of tags) {
      const normalizedTag = normalizeLanguage(tag)
      if (SUPPORTED_LANGS.includes(normalizedTag)) {
        return normalizedTag
      }
    }
  }

  // 1.5. Console Output / Terminal Log Signatures
  if (
    /^(\d+\.\s+Endpoint:|\$?\s*(?:curl|dotnet|npm|node)\s+.*?\n|\[(?:info|warn|error|debug|trace)\]|(?:\binfo|\bwarn|\bfail|\bdbug|\btrace|\bcrit):)/im.test(trimmed) &&
    !/\b(class|record|struct|interface|namespace|public|private|protected|async|Task|void|function|const|let|var)\b/.test(trimmed)
  ) {
    return 'text'
  }

  // 1.8. Razor / Blazor Directives
  if (
    /^\s*@page\s+['"]/m.test(trimmed) ||
    /\b@code\s*\{/m.test(trimmed) ||
    /^\s*@inject\s+\w+/m.test(trimmed) ||
    /@onclick\s*=/m.test(trimmed)
  ) {
    return 'razor'
  }

  // 2. Strong C# / .NET Syntax Signatures
  if (
    /\b(public|private|protected|internal)\s+(class|record|struct|interface|enum)\b/.test(trimmed) ||
    /\b(public|private|protected|internal)\s+(static\s+)?(async\s+)?(Task|ValueTask|void|string|int|bool|Span|ReadOnlySpan)\b/.test(trimmed) ||
    /\b(public|private|protected|internal)\s+readonly\b/.test(trimmed) ||
    /\b(IRequest|IRequestHandler|DbContext|DbSet|AsNoTracking|ToListAsync|FirstOrDefaultAsync|SaveChangesAsync)\b/.test(trimmed) ||
    /\b(ReadOnlySpan<|Span<|stackalloc\s+|ArrayPool<|MemoryExtensions|BoundedChannelOptions|Channel<)\b/.test(trimmed) ||
    /\b(using\s+var\s+|using\s+System|namespace\s+[A-Za-z0-9_.]+;?)/.test(trimmed) ||
    /\b\[(Fact|Theory|HttpGet|HttpPost|HttpPut|HttpDelete|Route|ApiController|Authorize)\]/.test(trimmed) ||
    /\b(CancellationToken\s+\w+|cancellationToken\b)/.test(trimmed) ||
    /\b(new\s+List<|new\s+Dictionary<|new\s+HashSet<|Console\.WriteLine)/.test(trimmed)
  ) {
    return 'csharp'
  }

  // 3. Strong Rust Syntax Signatures
  if (
    /\b(fn\s+\w+|pub\s+fn\s+|impl\s+|pub\s+struct\s+|pub\s+enum\s+|let\s+mut\s+|match\s+\w+\s*\{|unsafe\s*\{|println!|eprintln!|format!|&str|String::|Vec::|BufWriter|Result<|Option<)/.test(trimmed)
  ) {
    return 'rust'
  }

  // 3.5. Protocol Buffers / gRPC Signatures
  if (
    /^\s*syntax\s*=\s*['"]proto[23]['"]/m.test(trimmed) ||
    /\b(service\s+\w+\s*\{|rpc\s+\w+\s*\(|message\s+\w+\s*\{)/m.test(trimmed)
  ) {
    return 'proto'
  }

  // 4. Strong Go Syntax Signatures
  if (
    /\b(package\s+[a-zA-Z0-9_]+(?!\s*;)|func\s+\(?\w*\)?\s*\w+\(|fmt\.Print|fmt\.Sprintf|chan\s+\w+|go\s+func|make\(chan|make\(map|defer\s+\w+)/.test(trimmed)
  ) {
    return 'go'
  }

  // 5. Strong Python Syntax Signatures
  if (
    /\b(def\s+\w+\(|async\s+def\s+\w+\(|class\s+\w+\s*:|import\s+sys|import\s+os|print\(|__init__|self\.\w+|elif\s+)/.test(trimmed)
  ) {
    return 'python'
  }

  // 6. Strong Vue / TypeScript / JavaScript Signatures
  if (
    /(<template>|<script\s+lang="ts">|shallowRef<|ref<|reactive<|computed<|triggerRef\(|defineProps<|defineEmits<|defineComponent|export\s+default|export\s+const|import\s+.*\s+from\s+['"]|const\s+.*=\s+ref\(|useState\(|useEffect\(|useQueryClient\(|toggleFavorite|async\s+function\s+\w+|interface\s+[A-Z]|type\s+[A-Z]|const\s+\w+\s*:\s*|let\s+\w+\s*:\s*)/.test(trimmed)
  ) {
    return 'typescript'
  }

  // 7. Strong SQL / PostgreSQL DDL & Query Signatures
  if (
    trimmed.startsWith('--') ||
    /\b(CREATE\s+TABLE|CREATE\s+INDEX|CREATE\s+UNIQUE\s+INDEX|ALTER\s+TABLE|DROP\s+TABLE|CREATE\s+OR\s+REPLACE\s+FUNCTION)\b/i.test(trimmed) ||
    /\bSELECT\s+.+\s+FROM\s+/i.test(trimmed) ||
    /\bINSERT\s+INTO\s+/i.test(trimmed) ||
    /\bUPDATE\s+\w+\s+SET\s+/i.test(trimmed) ||
    /\bDELETE\s+FROM\s+/i.test(trimmed) ||
    /\bEXPLAIN\s+ANALYZE\b/i.test(trimmed) ||
    /\b(FILLFACTOR\s*=|VACUUM\s+ANALYZE)\b/i.test(trimmed) ||
    /\bFROM\s+pg_stat_/i.test(trimmed)
  ) {
    return 'sql'
  }

  // 8. Dockerfile Signatures
  if (/\b(FROM\s+[a-z0-9]|RUN\s+|ENTRYPOINT|COPY\s+|WORKDIR)\b/i.test(trimmed)) {
    return 'dockerfile'
  }

  // 9. JSON Syntax
  if ((trimmed.startsWith('{') && trimmed.endsWith('}')) || (trimmed.startsWith('[') && trimmed.endsWith(']'))) {
    try {
      JSON.parse(trimmed)
      return 'json'
    } catch {
      // not strict json
    }
  }

  // 10. Bash / Shell
  if (trimmed.startsWith('#!') || /^(curl|docker|npm|dotnet|git|sudo|chmod)\s+/m.test(trimmed)) {
    return 'bash'
  }

  // Language follows source content or plaintext; never guess from category
  return 'text'
}

export async function highlightCode(
  code: string,
  lang: string,
  theme?: string
): Promise<string> {
  if (!code) return ''

  try {
    const highlighter = await getShikiHighlighter()
    const normalizedLang = normalizeLanguage(lang)
    let targetLang = SUPPORTED_LANGS.includes(normalizedLang) ? normalizedLang : 'csharp'
    if (targetLang === 'vue' && !code.includes('<template') && !code.includes('<script')) {
      targetLang = 'typescript'
    }
    const loaded = await ensureShikiLanguage(targetLang)
    const effectiveLang = loaded ? targetLang : 'text'
    if (theme) {
      return highlighter.codeToHtml(code.trimEnd(), {
        lang: effectiveLang,
        theme
      })
    }
    return highlighter.codeToHtml(code.trimEnd(), {
      lang: effectiveLang,
      themes: {
        light: CODE_THEME_LIGHT,
        dark: CODE_THEME
      }
    })
  } catch (err) {
    console.warn('Shiki syntax highlighting fallback:', err)
    return ''
  }
}
