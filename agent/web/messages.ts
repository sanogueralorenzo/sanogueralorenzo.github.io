import { ArrowUp, Pause, Play, Reply, Square, ThumbsUp, Trash2, Pencil } from 'lucide'
import { button, edit, el, sheet, previewText } from './ui'
import { respond, deliver } from './composer'
import { api, type Row } from './connection'
import { context } from './pins'
import { fileLink } from './files'
import { copy, markdown, nativeImage } from './format'

export async function showReference(id: string, quote = '') {
  const original = document.getElementById('m-' + id)
  if (original) return original.scrollIntoView({ block: 'center' })
  const source = id ? await api('message', { key: id }) : { text: quote }
  sheet('Earlier message', el('p', '', source.text), markdown(source.answer || '', id))
}

export function message(row: Row, parent?: Row, previous?: HTMLElement, sameAnswer = false) {
  const { id, text, answer, goal, approval } = row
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
  bubble.append(el('div', 'prompt', text))
  const user = el('div', 'user')
  user.dataset.message = 'user'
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
        button(
          'Edit goal',
          () => edit('Edit goal', goal.objective, (v) => change('editGoal', v)),
          Pencil,
        ),
      )
    }
    controls.append(button('Clear goal', () => change('clearGoal'), Trash2))
    bar.append(el('strong', '', 'Goal · ' + goal.status), el('div', '', goal.objective), controls)
    article.append(bar)
  }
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
    actions.append(context(row))
    const assistant = el('div', 'assistant')
    assistant.dataset.message = 'answer'
    assistant.append(body, actions)
    article.append(assistant)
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
    state.dataset.message = 'state'
    state.setAttribute('role', 'status')
    const labels: Record<string, string> = {
      working: 'Working',
      stopped: 'Stopped',
      reconnecting: 'Reconnecting',
      failed: 'Couldn’t finish',
    }
    const progress = row.state === 'working' && !approval && row.progress?.trim()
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
      state.append(el('span', row.state, approval ? 'Waiting for approval' : labels[row.state]))
    }
    if (row.canStop) state.append(button('Stop', () => call('stop'), Square, true))
    if (row.state === 'stopped' && row.turn)
      state.append(
        button('Continue', () => deliver('send', { key: id, text: 'Continue.' }), Play, true),
      )
    if (!hasAnswer) state.append(context(row))
    article.append(state)
  }
  for (const item of row.queue || []) {
    const data = { expectedText: item.text, queuedId: item.id }
    const panel = el('div', 'queue')
    panel.dataset.message = 'queue-' + item.id
    const label = el('span', '', item.text)
    panel.append(label)
    if (item.editable)
      panel.append(
        button(
          'Edit queued message',
          () =>
            edit('Edit queued message', item.text, (value) =>
              call('editQueued', { ...data, text: value }),
            ),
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
