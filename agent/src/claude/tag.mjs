import { tagSession } from '@anthropic-ai/claude-agent-sdk'

const [, id, tag] = process.argv
await tagSession(id, tag || null)
