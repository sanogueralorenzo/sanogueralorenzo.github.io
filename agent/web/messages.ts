import { ArrowUp, Copy, Pause, Play, Quote, Reply, Square, ThumbsUp, Trash2, Pencil } from 'lucide'
import { marked } from 'marked'
import DOMPurify from 'dompurify'
import hljs from 'highlight.js/lib/core'
import js from 'highlight.js/lib/languages/javascript'
import rust from 'highlight.js/lib/languages/rust'
import python from 'highlight.js/lib/languages/python'
import shell from 'highlight.js/lib/languages/bash'
import { button, edit, el, toast, previewText } from './ui'
import { respond, deliver } from './composer'
import { api, type Row } from './connection'
hljs.registerLanguage('javascript', js)
hljs.registerLanguage('python', python)
hljs.registerLanguage('rust', rust)
hljs.registerLanguage('bash', shell)
hljs.registerAliases(['ts', 'typescript'], { languageName: 'javascript' })

function copy(value: string) {
  return button(
    'Copy',
    async () => {
      await navigator.clipboard.writeText(value)
      toast('Copied')
    },
    Copy,
  )
}
function markdown(value: string) {
  const answer = el('div', 'answer')
  const html = marked.parse(value, { async: false })
  answer.append(
    DOMPurify.sanitize(html, {
      RETURN_DOM_FRAGMENT: true,
      ALLOWED_TAGS: [
        'p',
        'br',
        'strong',
        'em',
        'del',
        'pre',
        'code',
        'blockquote',
        'a',
        'ul',
        'ol',
        'li',
        'h1',
        'h2',
        'h3',
        'h4',
        'h5',
        'h6',
        'hr',
        'table',
        'thead',
        'tbody',
        'tr',
        'td',
        'th',
      ],
      ALLOWED_ATTR: ['href', 'start', 'class'],
    })!,
  )
  for (const link of answer.querySelectorAll('a')) {
    if (!/^https?:\/\//i.test(link.getAttribute('href') || '')) link.removeAttribute('href')
    link.target = '_blank'
    link.rel = 'noopener noreferrer'
  }
  for (const code of answer.querySelectorAll('pre code')) {
    const text = code.textContent || ''
    const language = code.className.replace('language-', '')
    if (hljs.getLanguage(language) && text.length < 30000)
      code.innerHTML = hljs.highlight(text, { language }).value
    const head = el('div', 'language', language)
    head.append(copy(text))
    code.parentElement!.prepend(head)
  }
  return answer
}
function quote(row: Row, node: HTMLElement, value: string) {
  const b = button(
    'Quote',
    () => {
      const selection = getSelection()
      const passage =
        selection?.anchorNode && node.contains(selection.anchorNode) && node.contains(selection.focusNode)
          ? selection.toString().trim()
          : ''
      respond(row, passage || value)
      selection?.removeAllRanges()
    },
    Quote,
  )
  b.onmousedown = (e) => e.preventDefault()
  return b
}
export function message(row: Row, parent?: Row) {
  const { id, text, answer, goal, approval } = row
  const article = el('article')
  article.id = 'm-' + id
  const call = (action: string, fields: object = {}) => api(action, { key: id, turn: row.turn, ...fields })
  const bubble = el('div', 'bubble')
  if (row.quote || row.parent) {
    const reference = button(
      previewText(row.quote || parent?.answer || parent?.text || 'Earlier message'),
      () => document.getElementById('m-' + row.parent)?.scrollIntoView({ block: 'center' }),
    )
    reference.className = 'reference'
    reference.prepend(el('strong', '', row.quote === parent?.text ? 'You · ' : 'Agent · '))
    bubble.append(reference)
  }
  if (row.file) bubble.append(el('small', '', row.file))
  const prompt = el('div', 'prompt', text)
  bubble.append(prompt)
  const user = el('div', 'user')
  if (row.canStop && row.codex)
    user.append(
      button(
        'Edit and steer',
        () =>
          edit('Edit and steer', text, (value) =>
            deliver('redirect', { key: id, turn: row.turn, text: value }),
          ),
        Pencil,
      ),
    )
  else
    user.append(
      quote(row, prompt, text),
      button('Reply to message', () => respond(row, text), Reply),
    )
  user.append(bubble)
  if (text === 'Yes, go ahead.' && row.parent) article.dataset.reaction = row.parent
  else if (text || row.file) article.append(user)
  if (goal) {
    const bar = el('div', 'panel')
    const controls = el('div', 'actions')
    const change = (action: string, text?: string) => call(action, { expectedGoal: goal, text })
    if (goal.status !== 'complete') {
      const active = goal.status === 'active'
      controls.append(
        button(
          active ? 'Pause goal' : 'Resume goal',
          () => change(active ? 'pauseGoal' : 'resumeGoal'),
          active ? Pause : Play,
        ),
        button('Edit goal', () => edit('Edit goal', goal.objective, (v) => change('editGoal', v)), Pencil),
      )
    }
    controls.append(button('Clear goal', () => change('clearGoal'), Trash2))
    bar.append(el('strong', '', 'Goal · ' + goal.status), el('div', '', goal.objective), controls)
    article.append(bar)
  }
  for (const steer of row.steers) article.append(el('div', 'bubble steer', steer))
  if (answer) {
    const body = markdown(answer)
    const actions = el('div', 'actions')
    actions.append(
      button('Reply', () => respond({ ...row, text: previewText(answer) }), Reply),
      quote(row, body, answer),
      copy(answer),
    )
    if (row.state === 'ready') {
      const like = button(
        'Yes, go ahead.',
        async () => {
          await deliver('send', { key: id, text: 'Yes, go ahead.' })
          like.hidden = true
        },
        ThumbsUp,
      )
      like.className = 'like'
      actions.append(like)
    }
    article.append(body, actions)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) {
    const panel = el('div', 'panel')
    const allow = button('Allow', () => call('approve', { approvalId: approval.id, allow: true }))
    allow.className = 'primary'
    panel.append(
      el('strong', '', 'Allow this action?'),
      el('pre', '', approval.text),
      allow,
      button('Decline', () => call('approve', { approvalId: approval.id, allow: false })),
    )
    article.append(panel)
  }
  if (row.state !== 'ready') {
    const state = el('div', 'state')
    const labels: Record<string, string> = {
      working: 'Working',
      stopped: 'Stopped',
      reconnecting: 'Reconnecting',
      failed: 'Couldn’t finish',
    }
    state.append(el('span', row.state, approval ? 'Waiting for approval' : labels[row.state]))
    if (row.canStop) state.append(button('Stop', () => call('stop'), Square, true))
    if (row.state === 'stopped' && row.turn)
      state.append(button('Continue', () => deliver('send', { key: id, text: 'Continue.' }), Play, true))
    article.append(state)
  }
  for (const item of row.queue || []) {
    const data = { expectedText: item.text, queuedId: item.id }
    const panel = el('div', 'queue')
    const label = el('span', '', item.text)
    panel.append(label)
    if (item.editable)
      panel.append(
        button(
          'Edit queued message',
          () =>
            edit('Edit queued message', item.text, (value) => call('editQueued', { ...data, text: value })),
          Pencil,
        ),
      )
    if (row.canStop) panel.append(button('Steer', () => call('steer', data), ArrowUp, true))
    panel.append(button('Remove queued message', () => call('removeQueued', data), Trash2))
    article.append(panel)
  }
  if (row.recovery) {
    const data = { key: id, recoveryId: row.recovery.id }
    const panel = el('div', 'panel')
    panel.append(
      el('p', '', 'Check delivery before resending “' + row.recovery.text + '”'),
      button('Resend', () => deliver('send', data)),
      button('Dismiss', () => call('dismissSteer', data)),
    )
    article.append(panel)
  }
  return article
}
