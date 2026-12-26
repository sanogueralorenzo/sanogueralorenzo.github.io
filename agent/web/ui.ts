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
  const t = $('#toast')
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
    b.disabled = true
    try {
      await action()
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
  title.append(
    el('h2', '', name),
    button('Close', () => dialog.close(), X),
  )
  $('#sheet').replaceChildren(title, ...content)
  dialog.showModal()
}
export function edit(label: string, text: string, save: (value: string) => Promise<unknown>, maxLength = 32000) {
  const field = el('textarea')
  field.value = text
  field.rows = 5
  field.maxLength = maxLength
  field.setAttribute('aria-label', label)
  const submit = button('Save', async () => {
    await save(field.value)
    dialog.close()
  })
  submit.className = 'primary'
  sheet(label, field, submit)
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

export function providerLabel(key: string) {
  return key.split(':')[0].split('-').map(s => s.charAt(0).toUpperCase() + s.slice(1)).join(' ')
}

export function providerIcon(key: string) {
  const [provider] = key.split(/[:-]/)
  const img = el('img')
  img.src = provider === 'claude' ? claude : provider === 'gemini' ? gemini : codex
  img.alt = providerLabel(key)
  img.title = img.alt
  img.width = img.height = 16
  return img
}

export function threadLabel(key: string, { title, project }: Thread) {
  const name = el('span', '', title || 'Untitled conversation')
  name.title = title
  const mark = providerIcon(key)
  const label: HTMLElement[] = [mark]
  const account = mark.alt.split(' ').slice(1).join(' ')
  if (account) {
    const tag = el('small', 'account', account)
    tag.setAttribute('aria-hidden', 'true')
    label.push(tag)
  }
  label.push(name)
  if (project) {
    const folder = el('span', 'project', '· ' + project)
    folder.title = project
    label.push(folder)
  }
  return label
}

export function threadButton(key: string, thread: Thread, action: () => unknown) {
  const b = button('', action)
  b.append(...threadLabel(key, thread))
  return b
}
