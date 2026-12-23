const link = location.hash ? location.href : ''
history.replaceState(null, '', location.pathname)
function invitation() { return link }
function readConnection() { return sessionStorage.getItem('host') || '' }
function saveConnection(value) { sessionStorage.setItem('host', value) }

let recorder
let generation = 0
function cancelRecording() {
    generation++
    if (recorder) recorder.stream.getTracks().forEach(track => track.stop())
    recorder = null
}

async function record(ready, failed) {
    const current = ++generation
    try {
        const stream = await navigator.mediaDevices.getUserMedia({ audio: true })
        if (generation !== current) return stream.getTracks().forEach(track => track.stop())
        try {
            recorder = new MediaRecorder(stream)
            recorder.start()
            ready()
        } catch {
            stream.getTracks().forEach(track => track.stop())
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
