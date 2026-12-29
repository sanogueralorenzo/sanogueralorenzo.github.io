export type Thread = { title: string; project: string; unread?: string | null }
export type Shortcut = Thread & { key: string; updated: number }
export type Route = Readonly<{ provider: string; project: string }>
export type Destinations = Route & { providers: string[]; projects: string[] }
export type Row = Thread & {
  session: string
  model: string | null
  effort: string | null
  configuredProject: boolean
  progress: string | null
  progressCount: number
  durationMs: number | null
  completed: number | null
  deferred: boolean
  earlier: boolean
  previous: string | null
  id: string
  text: string
  answer: string
  images: ('upload' | 'generated')[]
  quote: string
  steers: string[]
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
}

export type Card = Pick<Row,
  'id' | 'session' | 'title' | 'answer' | 'project' | 'state' | 'turn' | 'canStop' | 'unread' | 'created' | 'completed'>

export type Recent = Pick<Row, 'id' | 'session' | 'created' | 'state' | 'unread'> & {
  preview?: Pick<Thread, 'title' | 'project'>
}

export type Chats = Readonly<{
  rows: readonly Recent[]
  current?: Row
  pins: readonly Shortcut[]
  destinations?: Destinations
  computer?: string
}>
export type ChangePin = (key: string, allow: boolean) => Promise<void>
