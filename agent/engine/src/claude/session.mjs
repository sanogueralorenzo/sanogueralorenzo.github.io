import { archiveSession, tagSession, unarchiveSession } from '@anthropic-ai/claude-agent-sdk'

const [, id, action] = process.argv
if (action === 'archive') await archiveSession(id)
else if (action === 'unarchive') await unarchiveSession(id)
else await tagSession(id, action || null)
