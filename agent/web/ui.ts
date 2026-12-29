import { ArrowLeft, createElement, X, type IconNode } from 'lucide'
export const motion = matchMedia('(prefers-reduced-motion: no-preference)')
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
  const svg = createElement(symbol)
  if (symbol === X) svg.setAttribute('viewBox', '2 2 20 20')
  node.replaceChildren(svg)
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
export const dialog = $<HTMLDialogElement>('#sheet-dialog')
dialog.onclose = () => {
  if (!dialog.open) $('#sheet').replaceChildren()
}
dialog.onclick = (e) => {
  if (e.target === dialog) dialog.close()
}
export function sheet(name: string, ...content: HTMLElement[]) {
  const title = el('div', 'title')
  title.tabIndex = -1
  title.autofocus = true
  const heading = el('h2', '', name)
  heading.id = 'sheet-title'
  title.append(heading, button('Close', () => dialog.close(), X))
  $('#notice').hidden = true
  $('#sheet').replaceChildren(title, ...content)
  if (!dialog.open) dialog.showModal()
  else title.focus()
  return title
}

export function nestedSheet(name: string, back: (() => void) | undefined, ...content: HTMLElement[]) {
  const header = sheet(name, ...content)
  if (back) header.prepend(button('Back', back, ArrowLeft))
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
