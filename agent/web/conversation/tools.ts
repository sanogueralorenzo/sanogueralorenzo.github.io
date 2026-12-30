import {
  Bot, Clock, FilePenLine, FileText, FolderOpen, Globe, Image, ListChecks, PanelsTopLeft,
  Search, SquareTerminal, Wrench, createElement,
} from 'lucide'
import type { ToolCall } from '../chats/types'
import { el } from '../ui'

const icons = {
  browser: PanelsTopLeft,
  terminal: SquareTerminal,
  read: FileText,
  edit: FilePenLine,
  search: Search,
  folder: FolderOpen,
  web: Globe,
  image: Image,
  agent: Bot,
  plan: ListChecks,
  wait: Clock,
  other: Wrench,
}

export function toolLabel({ tool, title }: ToolCall) {
  const label = el('span', 'tool-label')
  const icon = createElement(icons[tool] ?? Wrench)
  icon.setAttribute('aria-hidden', 'true')
  label.append(icon, title)
  return label
}
