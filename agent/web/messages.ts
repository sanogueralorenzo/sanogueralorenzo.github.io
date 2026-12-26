import { Play, Reply, Square, ThumbsUp, Pencil } from 'lucide'
import { button, edit, el, sheet, previewText } from './ui'
import { respond, deliver } from './composer'
import { api, type Row } from './connection'
import { fileLink } from './files'
import { copy, markdown, nativeImage } from './format'

export async function showReference(id: string, quote = '') {
  const original = document.getElementById('m-' + id)
  if (original) return original.scrollIntoView({ block: 'center' })
  const source = id ? await api('message', { key: id }) : { text: quote }
  sheet('Earlier message', el('p', '', source.text), markdown(source.answer || '', id))
}

const prompts = new ResizeObserver((entries) => {
  for (const { target } of entries) {
    const node = target as HTMLElement
    const long = node.scrollHeight > 3 * parseFloat(getComputedStyle(node).lineHeight) + 1
    if (long) {
      node.setAttribute('role', 'button')
      node.tabIndex = 0
      node.ariaExpanded ??= 'false'
    } else {
      node.removeAttribute('role')
      node.removeAttribute('tabindex')
      node.removeAttribute('aria-expanded')
    }
  }
})

function promptText(text: string) {
  const node = el('div', 'prompt', text)
  node.onclick = () => {
    if (!node.ariaExpanded || !getSelection()?.isCollapsed) return
    node.ariaExpanded = String(node.ariaExpanded !== 'true')
    node.scrollIntoView({ block: 'nearest' })
  }
  node.onkeydown = (event) => {
    if (event.key === 'Enter' || event.key === ' ') {
      event.preventDefault()
      node.click()
    }
  }
  prompts.observe(node)
  return node
}

export function message(row: Row, parent?: Row, previous?: HTMLElement, sameAnswer = false) {
  const { id, text, answer, approval } = row
  const article = el('article')
  article.id = 'm-' + id
  const call = (action: string, fields: object = {}) =>
    api(action, { key: id, turn: row.turn, ...fields })
  const bubble = el('div', 'bubble')
  if (row.quote || row.parent) {
    const reference = button(
      previewText(row.quote || parent?.answer || parent?.text || 'Earlier message'),
      () => showReference(row.parent, row.quote),
    )
    reference.className = 'reference'
    reference.prepend(el('strong', '', row.quote === parent?.text ? 'You · ' : 'Agent · '))
    bubble.append(reference)
  }
  if (row.uploaded)
    bubble.append(previous?.querySelector('.bubble .attachment') || fileLink(id, '', row.file))
  else if (row.file) bubble.append(el('small', '', row.file))
  row.images.forEach((kind, index) => {
    if (kind === 'upload') bubble.append(nativeImage(id, index, previous))
  })
  const previousPrompt = previous?.querySelector<HTMLElement>('.prompt')
  if (text) bubble.append(previousPrompt?.textContent === text ? previousPrompt : promptText(text))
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
  else user.append(button('Reply to message', () => respond(row, true), Reply))
  user.append(bubble)
  if (text === 'Yes, go ahead.' && row.parent) article.dataset.reaction = row.parent
  if (text || row.file) article.append(user)
  for (const steer of row.steers) article.append(el('div', 'bubble steer', steer))
  const hasAnswer = answer || row.images.includes('generated')
  if (hasAnswer) {
    const body =
      (sameAnswer && previous?.querySelector<HTMLElement>('.answer')) || markdown(answer, id)
    row.images.forEach((kind, index) => {
      if (kind === 'generated' && !body.querySelector('[data-image="' + index + '"]'))
        body.append(nativeImage(id, index))
    })
    const actions = el('div', 'actions')
    actions.append(button('Reply', () => respond(row), Reply))
    if (answer) actions.append(copy(answer))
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
    const assistant = el('div', 'assistant')
    assistant.append(body, actions)
    article.append(assistant)
  }
  if (row.error) article.append(el('p', 'error', row.error))
  if (approval) {
    const panel = el('div', 'panel approval')
    const allow = button('Allow', () => call('approve', { approvalId: approval.id, allow: true }))
    allow.className = 'primary'
    const choices = el('div', 'choices')
    if (row.canStop) choices.append(button('Stop', () => call('stop'), Square, true))
    choices.append(button('Decline', () => call('approve', { approvalId: approval.id, allow: false })), allow)
    panel.append(el('strong', '', 'Allow this action?'), el('pre', '', approval.text), choices)
    article.append(panel)
  }
  if (!approval && row.state !== 'ready') {
    const state = el('div', 'state')
    state.setAttribute('role', 'status')
    const labels: Record<string, string> = {
      working: 'Working',
      stopped: 'Stopped',
      reconnecting: 'Reconnecting',
      failed: 'Couldn’t finish',
    }
    const progress = row.state === 'working' && row.progress?.trim()
    if (progress) {
      const line = el('button', 'working', 'Working · ' + progress)
      line.type = 'button'
      line.ariaExpanded = previous?.querySelector('.working')?.ariaExpanded || 'false'
      line.onclick = () => {
        line.ariaExpanded = String(line.ariaExpanded !== 'true')
        if (line.ariaExpanded === 'true') state.scrollIntoView({ block: 'nearest' })
      }
      state.append(line)
    } else {
      state.append(el('span', row.state, labels[row.state]))
    }
    if (row.canStop) state.append(button('Stop', () => call('stop'), Square, true))
    if (row.state === 'stopped' && row.turn)
      state.append(
        button('Continue', () => deliver('send', { key: id, text: 'Continue.' }), Play, true),
      )
    article.append(state)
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
