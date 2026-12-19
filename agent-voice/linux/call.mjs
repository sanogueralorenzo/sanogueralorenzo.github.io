import { spawn } from 'node:child_process'
import wrtc from '@roamhq/wrtc'
import { startSession } from '../session.mjs'

const { RTCAudioSource, RTCAudioSink } = wrtc.nonstandard
const peer = new wrtc.RTCPeerConnection()
const channel = peer.createDataChannel('oai-events')
const source = new RTCAudioSource()
const track = source.createTrack()
peer.addTrack(track)

let recorder, player, sink
const offer = await peer.createOffer()
await peer.setLocalDescription(offer)
const stop = startSession(offer.sdp, sdp => peer.setRemoteDescription({ type: 'answer', sdp }), () => {
  clearTimeout(timeout)
  channel.onopen = null
  recorder?.kill()
  player?.kill()
  sink?.stop()
  track.stop()
  peer.close()
})
const timeout = setTimeout(stop, 30000)

function audio(mode, rate, channels) {
  const child = spawn('pacat', [
    mode, '--raw', '--format=s16le', '--latency-msec=40', '--client-name=Agent Voice',
    '--rate=' + rate, '--channels=' + channels
  ])
  child.on('error', stop)
  child.on('exit', stop)
  child.stdin.on('error', stop)
  child.stderr.resume()
  return child
}

channel.onopen = () => {
  clearTimeout(timeout)
  recorder = audio('--record', 48000, 1)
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
channel.onclose = stop
peer.onconnectionstatechange = () => {
  if (['failed', 'disconnected', 'closed'].includes(peer.connectionState)) stop()
}
peer.ontrack = ({ track }) => {
  sink = new RTCAudioSink(track)
  sink.ondata = ({ samples, sampleRate, channelCount }) => {
    player ??= audio('--playback', sampleRate, channelCount)
    if (player.stdin.writableLength < 48000) player.stdin.write(Buffer.from(samples.buffer, samples.byteOffset, samples.byteLength))
  }
}
