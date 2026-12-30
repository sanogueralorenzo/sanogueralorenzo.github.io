import hljs from 'highlight.js/lib/core'
import js from 'highlight.js/lib/languages/javascript'
import rust from 'highlight.js/lib/languages/rust'
import python from 'highlight.js/lib/languages/python'
import shell from 'highlight.js/lib/languages/bash'
import json from 'highlight.js/lib/languages/json'
import kotlin from 'highlight.js/lib/languages/kotlin'
import swift from 'highlight.js/lib/languages/swift'
import sql from 'highlight.js/lib/languages/sql'
import css from 'highlight.js/lib/languages/css'
import xml from 'highlight.js/lib/languages/xml'
hljs.registerLanguage('javascript', js)
hljs.registerLanguage('python', python)
hljs.registerLanguage('rust', rust)
hljs.registerLanguage('bash', shell)
hljs.registerLanguage('json', json)
hljs.registerLanguage('kotlin', kotlin)
hljs.registerLanguage('swift', swift)
hljs.registerLanguage('sql', sql)
hljs.registerLanguage('css', css)
hljs.registerLanguage('xml', xml)
hljs.registerAliases(['ts', 'typescript'], { languageName: 'javascript' })

export function highlight(code: HTMLElement) {
  const language = code.className.replace('language-', '')
  if (code.isConnected && hljs.getLanguage(language)) code.innerHTML = hljs.highlight(code.textContent, { language }).value
}
