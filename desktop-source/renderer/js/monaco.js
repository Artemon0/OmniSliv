// Ленивая загрузка редактора Monaco (AMD сборка из node_modules) и определение языка по расширению.
let loading = null;

export function loadMonaco() {
  if (window.monaco) return Promise.resolve(window.monaco);
  if (loading) return loading;
  loading = new Promise((resolve, reject) => {
    const base = new URL('../node_modules/monaco-editor/min/vs', document.baseURI).href;
    const s = document.createElement('script');
    s.src = base + '/loader.js';
    s.onerror = () => reject(new Error('Не удалось загрузить Monaco'));
    s.onload = () => {
      window.require.config({ paths: { vs: base } });
      window.require(['vs/editor/editor.main'], () => {
        defineThemes(window.monaco);
        resolve(window.monaco);
      }, reject);
    };
    document.head.appendChild(s);
  });
  return loading;
}

function defineThemes(monaco) {
  monaco.editor.defineTheme('omni-dark', {
    base: 'vs-dark', inherit: true, rules: [],
    colors: { 'editor.background': '#11131a', 'editorGutter.background': '#11131a', 'editor.lineHighlightBackground': '#1a1d27', 'editorLineNumber.foreground': '#4b5263' },
  });
  monaco.editor.defineTheme('omni-light', { base: 'vs', inherit: true, rules: [], colors: { 'editor.background': '#ffffff' } });
}

export const monacoTheme = () => (document.documentElement.dataset.theme === 'light' ? 'omni-light' : 'omni-dark');

const LANGS = {
  js: 'javascript', mjs: 'javascript', cjs: 'javascript', jsx: 'javascript', ts: 'typescript', tsx: 'typescript', json: 'json', jsonc: 'json',
  html: 'html', htm: 'html', vue: 'html', svelte: 'html', css: 'css', scss: 'scss', less: 'less', md: 'markdown', markdown: 'markdown',
  cs: 'csharp', csx: 'csharp', fs: 'fsharp', vb: 'vb', py: 'python', pyw: 'python', rs: 'rust', go: 'go', java: 'java', kt: 'kotlin', kts: 'kotlin',
  scala: 'scala', c: 'c', h: 'cpp', cpp: 'cpp', cc: 'cpp', hpp: 'cpp', cxx: 'cpp', m: 'objective-c', swift: 'swift', dart: 'dart',
  php: 'php', rb: 'ruby', lua: 'lua', pl: 'perl', r: 'r', sql: 'sql', sh: 'shell', bash: 'shell', zsh: 'shell', ps1: 'powershell', psm1: 'powershell',
  bat: 'bat', cmd: 'bat', xml: 'xml', csproj: 'xml', fsproj: 'xml', props: 'xml', targets: 'xml', svg: 'xml', xaml: 'xml', resx: 'xml', config: 'xml',
  yml: 'yaml', yaml: 'yaml', toml: 'ini', ini: 'ini', cfg: 'ini', env: 'ini', properties: 'ini', dockerfile: 'dockerfile', graphql: 'graphql', gql: 'graphql',
  sol: 'sol', ex: 'elixir', exs: 'elixir', clj: 'clojure', coffee: 'coffeescript', pas: 'pascal', tf: 'hcl', hcl: 'hcl', proto: 'proto', twig: 'twig',
};

export function langFor(path) {
  const name = path.split(/[\\/]/).pop().toLowerCase();
  if (name === 'dockerfile') return 'dockerfile';
  if (name === 'makefile') return 'shell';
  const ext = name.includes('.') ? name.split('.').pop() : '';
  return LANGS[ext] || 'plaintext';
}
