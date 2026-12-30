export type Thread = Readonly<{ title: string; project: string; unread?: string | null }>
export type Shortcut = Thread & Readonly<{ key: string; updated: number }>
export type Chat = Shortcut & Readonly<{ configuredProject?: boolean; working?: boolean }>
export type Route = Readonly<{ provider: string; project: string }>
export type Destinations = Route & Readonly<{ providers: readonly string[]; projects: readonly string[] }>
export type ToolCall = Readonly<{
  tool: 'browser' | 'terminal' | 'read' | 'edit' | 'search' | 'folder' | 'web' | 'image' | 'agent' | 'plan' | 'wait' | 'other'
  title: string
}>
export type ProgressUpdate = string | ToolCall
export type Row = Thread & Readonly<{
  session: string
  model: string | null
  effort: string | null
  configuredProject: boolean
  progress: ProgressUpdate | null
  progressCount: number
  durationMs: number | null
  completed: number | null
  deferred: boolean
  earlier: boolean
  previous: string | null
  id: string
  text: string
  answer: string
  images: readonly ('upload' | 'generated')[]
  quote: string
  steers: readonly string[]
  state: 'working' | 'ready' | 'stopped' | 'failed' | 'reconnecting'
  error: string
  file: string
  uploadExtension: string | null
  parent: string
  created: number
  canStop: boolean
  turn: string | null
  codex: boolean
  approval: { id: string; text: string } | null
  recovery: { id: string; text: string } | null
}>

export type Card = Pick<Row,
  'session' | 'title' | 'answer' | 'project' | 'configuredProject' | 'state' | 'turn' | 'canStop' | 'unread' | 'created' | 'completed'>
  & Partial<Pick<Row, 'progress'>> & Readonly<{ id: string | null }>

export type Recent = Pick<Row, 'id' | 'session' | 'created' | 'state' | 'unread'>

export function isActive(row: Pick<Recent, 'state'>) {
  return row.state === 'working' || row.state === 'reconnecting'
}

export type Chats = Readonly<{
  rows: readonly Recent[]
  current?: Row
  pins: readonly Shortcut[]
  destinations?: Destinations
  computer?: string
}>
export type ChangePin = (key: string, allow: boolean) => Promise<void>
