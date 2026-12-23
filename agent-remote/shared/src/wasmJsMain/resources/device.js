const link = location.hash ? location.href : ''
history.replaceState(null, '', location.pathname)
function invitation() { return link }
function readConnection() { return sessionStorage.getItem('host') || '' }
function saveConnection(value) { sessionStorage.setItem('host', value) }
function readRecentHours() { return Number(localStorage.getItem('recentHours')) }
function saveRecentHours(hours) { localStorage.setItem('recentHours', hours) }

let recorder
let meter
const samples = new Float32Array(2048)

function recordingLevel() {
    if (!meter) return 0
    meter.getFloatTimeDomainData(samples)
    let peak = 0
    for (const v of samples) peak = Math.max(peak, Math.abs(v))
    return peak
}

let generation = 0
function cancelRecording() {
    generation++
    if (recorder) recorder.stream.getTracks().forEach(track => track.stop())
    recorder = null
    meter?.context.close()
    meter = null
}

async function record(ready, failed) {
    const current = ++generation
    try {
        const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
        if (generation !== current) return stream.getTracks().forEach(track => track.stop())
        try {
            recorder = new MediaRecorder(stream)
            recorder.start()
            if (window.AudioContext) {
                const audio = new AudioContext()
                meter = audio.createAnalyser()
                audio.createMediaStreamSource(stream).connect(meter)
            }
            ready()
        } catch {
            stream.getTracks().forEach(track => track.stop())
            cancelRecording()
            failed()
        }
    } catch {
        failed()
    }
}

function stopRecording(ready, failed) {
    if (!recorder) return failed()
    const capture = recorder
    capture.ondataavailable = ({ data }) => {
        const reader = new FileReader()
        reader.onload = () => ready(data.type.split(';')[0], reader.result.split(',')[1])
        reader.onerror = failed
        reader.readAsDataURL(data)
    }
    capture.onerror = failed
    capture.stop()
    cancelRecording()
}

function cameraAvailableOnDevice() {
    return navigator.maxTouchPoints > 0 && 'capture' in document.createElement('input')
}

function pickAttachment(source, done) {
    const input = document.createElement('input')
    input.type = 'file'
    input.accept = source === 'Files' ? 'image/png,image/jpeg,image/webp,.docx,.pdf,text/*,.md,.json' : 'image/*'
    if (source === 'Camera') input.capture = 'environment'
    input.oncancel = () => done('', '', '')
    input.onchange = () => {
        const file = input.files[0]
        if (!file) return done('', '', '')
        if (!file.size) return done('The file is empty.', '', '')
        if (file.size > 6 * 1024 * 1024) return done('Choose a file up to 6 MB.', '', '')
        const reader = new FileReader()
        reader.onload = () => done(file.name, file.type, reader.result.split(',')[1])
        reader.onerror = () => done('Couldn’t read that file.', '', '')
        reader.readAsDataURL(file)
    }
    input.click()
}
