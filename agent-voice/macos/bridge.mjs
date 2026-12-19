import { createInterface } from 'node:readline'
import { startSession } from './session.mjs'

const input = createInterface({ input: process.stdin })
input.once('line', offer => {
  const stop = startSession(JSON.parse(offer), sdp => {
    process.stdout.write(JSON.stringify(sdp) + '\n')
  }, () => process.stdout.end())
  input.once('close', stop)
  process.stdout.on('error', stop)
})
