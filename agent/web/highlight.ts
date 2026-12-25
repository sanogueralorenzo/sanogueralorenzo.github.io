import hljs from 'highlight.js/lib/core'
import js from 'highlight.js/lib/languages/javascript'
import rust from 'highlight.js/lib/languages/rust'
import python from 'highlight.js/lib/languages/python'
import shell from 'highlight.js/lib/languages/bash'
hljs.registerLanguage('javascript', js)
hljs.registerLanguage('python', python)
hljs.registerLanguage('rust', rust)
hljs.registerLanguage('bash', shell)
hljs.registerAliases(['ts', 'typescript'], { languageName: 'javascript' })

export function highlight(code: HTMLElement, language: string, text: string) {
  if (hljs.getLanguage(language)) code.innerHTML = hljs.highlight(text, { language }).value
}
