import claude from '@lobehub/icons-static-svg/icons/claude-color.svg'
import codex from '@lobehub/icons-static-svg/icons/codex-color.svg'
import gemini from '@lobehub/icons-static-svg/icons/gemini-color.svg'
import type { Thread } from './connection'
import { createElement, X, type IconNode } from 'lucide'
export const $ = <T extends HTMLElement = HTMLElement>(selector: string) =>
  document.querySelector<T>(selector)!
export function el<K extends keyof HTMLElementTagNameMap>(name: K, cls = '', text = '') {
  const element = document.createElement(name)
  element.className = cls
  element.textContent = text
  return element
}
let timer = 0
export function toast(error: unknown) {
  const t = dialog.open ? $('#notice') : $('#toast')
  $('#notice').hidden = $('#toast').hidden = true
  t.hidden = false
  t.textContent = error instanceof Error ? error.message : String(error)
  clearTimeout(timer)
  timer = window.setTimeout(() => (t.hidden = true), 5000)
}
export function icon(node: HTMLElement, label: string, symbol: IconNode) {
  node.replaceChildren(createElement(symbol))
  node.setAttribute('aria-label', label)
  node.title = label
}
export function button(label: string, action: () => unknown, symbol?: IconNode, showLabel = false) {
  const b = el('button')
  b.type = 'button'
  if (symbol) icon(b, label, symbol)
  if (!symbol || showLabel) b.append(label)
  b.onclick = async () => {
    if (b.disabled) return
    try {
      const result = action()
      if (result instanceof Promise) {
        b.disabled = true
        await result
      }
    } catch (err) {
      toast(err)
    } finally {
      b.disabled = false
    }
  }
  return b
}
export const dialog = $<HTMLDialogElement>('dialog')
dialog.onclick = (e) => {
  if (e.target === dialog) dialog.close()
}
export function sheet(name: string, ...content: HTMLElement[]) {
  const title = el('div', 'title')
  const heading = el('h2', '', name)
  heading.id = 'sheet-title'
  title.append(heading, button('Close', () => dialog.close(), X))
  $('#notice').hidden = true
  $('#sheet').replaceChildren(title, ...content)
  if (!dialog.open) dialog.showModal()
  else title.querySelector('button')!.focus()
  return title
}

export function confirmAction(label: string, detail: string, action: () => unknown) {
  const controls = el('div', 'choices')
  const accept = button(label, async () => {
    await action()
    if (controls.isConnected) dialog.close()
  })
  accept.className = 'primary'
  controls.append(button('Cancel', () => dialog.close()), accept)
  sheet(label + '?', el('p', '', detail), controls)
}
export function edit(label: string, text: string, save: (value: string) => Promise<unknown>, maxLength = 32000) {
  const field = el('textarea')
  field.value = text
  field.rows = 5
  field.maxLength = maxLength
  field.setAttribute('aria-label', label)
  const submit = button('Save', async () => {
    await save(field.value)
    if (field.isConnected) dialog.close()
  })
  submit.className = 'primary'
  sheet(label, field, submit)
  field.onkeydown = (event) => {
    if (event.key === 'Enter' && (event.metaKey || event.ctrlKey) && !event.isComposing) {
      event.preventDefault()
      submit.click()
    }
  }
  field.focus()
}

export function previewText(text: string) {
  const plain = text
    .replace(/^#+\s+/gm, '')
    .replace(/[*_`]/g, '')
    .replace(/\s+/g, ' ')
    .trim()
  return plain.length > 100 ? plain.slice(0, 100).trimEnd() + '…' : plain
}

export function providerBadge(key: string, placement: 'picker' | 'list' | 'header' = 'picker') {
  const showProvider = placement === 'picker'
  const [provider, ...instance] = key.split(':')[0].split(/[-_]/)
  const capitalize = (word: string) => word.charAt(0).toUpperCase() + word.slice(1)
  const name = capitalize(provider)
  const account = instance.map(capitalize).join(' ')
  const img = el('img')
  if (placement === 'header' && (provider === 'codex' || provider === 'claude')) img.src = `/${provider}.png`
  else img.src = provider === 'claude' ? claude : provider === 'gemini' ? gemini : codex
  img.alt = account || !showProvider ? name : ''
  img.title = img.alt
  img.width = img.height = 16
  return { icon: img, label: account || (showProvider ? name : '') }
}

export function projectLabel(project: string) {
  return project === '~' ? 'Home folder' : project
}

export function threadLabel(key: string, { title, project }: Thread, placement: 'header' | 'list' = 'header') {
  const label = el('span', 'thread-label')
  const name = el('span', 'thread-name', title || 'Untitled conversation')
  name.title = title
  const provider = providerBadge(key, placement)
  const detail = [provider.label, projectLabel(project)].filter(Boolean).join(' · ')
  label.append(name)
  if (detail) label.append(el('small', 'thread-info', detail))
  return [provider.icon, label]
}

export function threadButton(key: string, thread: Thread, action: () => unknown) {
  const b = button('', action)
  b.className = 'thread-button'
  b.append(...threadLabel(key, thread, 'list'))
  return b
}
