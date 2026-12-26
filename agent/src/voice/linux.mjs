import { spawn } from 'node:child_process'
import { createInterface } from 'node:readline'
import wrtc from '@roamhq/wrtc'

const { RTCAudioSource, RTCAudioSink } = wrtc.nonstandard
const peer = new wrtc.RTCPeerConnection()
const channel = peer.createDataChannel('oai-events')
const source = new RTCAudioSource()
const track = source.createTrack()
peer.addTrack(track)

let recorder, player, sink
function end(code) {
  recorder?.kill()
  player?.kill()
  sink?.stop()
  track.stop()
  peer.close()
  process.exit(code)
}
function audio(mode, rate, channels) {
  const child = spawn('pacat', [
    mode, '--raw', '--format=s16le', '--latency-msec=40', '--client-name=Agent Voice',
    '--rate=' + rate, '--channels=' + channels,
  ])
  child.on('error', () => {
    console.error('Install pacat and check PulseAudio or PipeWire.')
    end(1)
  })
  child.on('exit', () => end(1))
  child.stdin.on('error', () => end(1))
  child.stderr.pipe(process.stderr)
  return child
}

channel.onopen = () => {
  recorder = audio('--record', 48000, 1)
  recorder.on('spawn', () => console.log('ready'))
  let pending = Buffer.alloc(0)
  recorder.stdout.on('data', chunk => {
    pending = Buffer.concat([pending, chunk])
    while (pending.length >= 960) {
      const samples = new Int16Array(pending.buffer.slice(pending.byteOffset, pending.byteOffset + 960))
      source.onData({ samples, sampleRate: 48000, bitsPerSample: 16, channelCount: 1, numberOfFrames: 480 })
      pending = pending.subarray(960)
    }
  })
}
channel.onclose = () => end(0)
peer.onconnectionstatechange = () => {
  if (['failed', 'disconnected'].includes(peer.connectionState)) end(1)
}
peer.ontrack = ({ track }) => {
  sink = new RTCAudioSink(track)
  sink.ondata = ({ samples, sampleRate, channelCount }) => {
    player ??= audio('--playback', sampleRate, channelCount)
    if (player.stdin.writableLength < 48000)
      player.stdin.write(Buffer.from(samples.buffer, samples.byteOffset, samples.byteLength))
  }
}
const input = createInterface({ input: process.stdin })
input.on('close', () => end(0))
input.once('line', async line => {
  await peer.setRemoteDescription({ type: 'answer', sdp: JSON.parse(line) })
})
const offer = await peer.createOffer()
await peer.setLocalDescription(offer)
console.log(JSON.stringify(offer.sdp))
