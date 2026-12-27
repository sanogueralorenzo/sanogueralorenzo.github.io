import { ArrowLeft, Brain, Check, ChevronRight, createElement } from 'lucide'
import { api, type Row } from '../connection'
import { button, dialog, el, projectLabel, providerBadge, sheet } from '../ui'

type Model = {
  model: string
  displayName: string
  supportedReasoningEfforts: { reasoningEffort: string }[]
}
type Settings = Pick<Row, 'model' | 'effort'>

function modelName(model: string) {
  if (model.startsWith('gpt-'))
    return model.replace(/^gpt-/, 'GPT-').replace('-codex', ' Codex').replace(/-[a-z]/g, c => c.toUpperCase())
  if (model.startsWith('claude-'))
    return model.replace(/-\d{8}$/, '').replace(/(\d)-(\d)/, '$1.$2')
      .replaceAll('-', ' ').replace(/\b[a-z]/g, c => c.toUpperCase())
  return model
}

export function shortModelName(model: string) {
  return modelName(model)
    .replace(/^GPT-[\d.]+[ -]/, '')
    .replace(/^Claude (?:[\d.]+ )?([A-Za-z]+)(?: [\d.]+)?$/, '$1')
}

export function effortName(value?: string | null) {
  return value === 'xhigh' ? 'Extra high' : value?.replace(/^./, c => c.toUpperCase())
}

export function openModels(row: Row, changed: (settings: Settings) => void) {
  const { icon, label } = providerBadge(row.session, false)
  const project = [label, projectLabel(row.project)].filter(Boolean).join(' · ')
  const show = () => {
    const model = option('Model', row.model ? modelName(row.model) : 'Default', icon)
    const effort = option('Reasoning', effortName(row.effort) || 'Default', createElement(Brain))
    sheet(row.title || 'Untitled conversation', el('div', 'connection', project), model, effort)
  }

  function option(name: string, value: string, icon: Element) {
    const item: HTMLElement = row.codex ? button('', () => choices(name, item)) : el('div')
    item.className = 'model-setting'
    item.append(icon, name, el('span', '', value))
    if (row.codex) item.append(createElement(ChevronRight))
    return item
  }

  async function choices(name: string, item: HTMLElement) {
    const key = row.id
    const data: Settings & { models: Model[] } = await api('models', { key })
    if (!dialog.open || !item.isConnected) return
    const choosingModel = name === 'Model'
    const options = choosingModel
      ? data.models.map(m => ({ value: m.model, label: m.displayName || modelName(m.model) }))
      : data.models.find(m => m.model === data.model)?.supportedReasoningEfforts
        .map(e => ({ value: e.reasoningEffort, label: effortName(e.reasoningEffort)! }))
    if (!options?.length) throw Error(choosingModel ? 'No models available.' : 'No reasoning options for this model.')
    const selected = choosingModel ? data.model : data.effort
    const list = el('div', 'chat-list destinations')
    for (const { value, label } of options) {
      const choice = button(label, async () => {
        if (value !== selected) {
          const settings = choosingModel ? { model: value } : { effort: value }
          const confirmed: Settings = await api('setModel', { key, settings })
          changed(confirmed)
        }
        if (dialog.open && list.isConnected) dialog.close()
      })
      if (value === selected) {
        choice.ariaCurrent = 'true'
        choice.append(createElement(Check))
      }
      list.append(choice)
    }
    sheet(name, list).prepend(button('Back', show, ArrowLeft))
  }
  show()
}
