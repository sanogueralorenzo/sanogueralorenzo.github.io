package remote

import androidx.compose.foundation.text.input.TextFieldState
import androidx.compose.foundation.text.input.setTextAndPlaceCursorAtEnd
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlin.uuid.Uuid

enum class Screen { Pair, Sessions, New, Turn, Settings }
enum class Mic { Off, Starting, On, Transcribing }

class Remote(private val device: Device, private val scope: CoroutineScope) {
    var screen by mutableStateOf(Screen.Pair)
    var sessions by mutableStateOf(emptyList<Session>())
    var key by mutableStateOf("")
    var providers by mutableStateOf(emptyList<String>())
    var provider by mutableStateOf("codex")
    val folder = TextFieldState()
    var cwd: String
        get() = folder.text.toString()
        set(value) { folder.setTextAndPlaceCursorAtEnd(value) }
    var home by mutableStateOf("")
    var computer by mutableStateOf("")
    var connected by mutableStateOf(false)
    var pending by mutableStateOf(false)
    var loading by mutableStateOf(false)
    var notice by mutableStateOf("")
    var mic by mutableStateOf(Mic.Off)
    var turn by mutableStateOf<Turn?>(null)
        private set
    var goal by mutableStateOf<Goal?>(null)
        private set
    private val drafts = mutableMapOf<String, TextFieldState>()
    private var client: Connection? = null
    private var watcher: Job? = null
    private var visible = true
    private var voice: Job? = null
    private var retry: Pair<String, String>? = null
    val selected get() = sessions.find { it.key == key }
    val editor get() = drafts.getOrPut(key) { TextFieldState() }
    var draft: String
        get() = editor.text.toString()
        set(value) { editor.setTextAndPlaceCursorAtEnd(value) }
    val busy get() = pending || turn?.busy == true || selected?.busy == true
    val steering get() = key.startsWith("codex:") && turn?.canStop == true
    val canSubmit get() = connected && !loading && !pending && mic == Mic.Off && (!busy || steering)

    fun start(link: String) {
        val stored = device.load()
        if (link.isNotBlank()) pair(link)
        else if (stored.isNotBlank()) {
            try { connect(stored) } catch (_: Exception) { notice = "Pair this device again." }
        }
    }

    private fun connect(link: String) {
        client = Connection(device, link)
        screen = Screen.Sessions
        watch()
    }

    private fun action(block: suspend () -> Unit) {
        if (pending) return
        pending = true
        notice = ""
        scope.launch {
            try { block() }
            catch (e: CancellationException) { throw e }
            catch (e: Problem) { notice = e.message.orEmpty() }
            catch (_: Exception) { notice = "Couldn’t reach the host. Check the link and your network." }
            finally { pending = false }
        }
    }

    fun pair(link: String) = action {
        val pairing = Connection(device, link.trim())
        val saved = try { pairing.pair() } finally { pairing.close() }
        device.save(saved)
        connect(saved)
    }

    fun visibility(active: Boolean) {
        if (active == visible) return
        visible = active
        if (active) watch() else watcher?.cancel()
    }

    private fun watch(force: Boolean = false) {
        if (!visible) return
        watcher?.cancel()
        val connection = client ?: return
        val viewing = key
        watcher = scope.launch {
            var since = 0L
            var backoff = 1000L
            while (isActive) {
                try {
                    val result = connection.call("sync", viewing, since, force && since == 0L)
                    if (!isActive) return@launch
                    result.sessions?.let { sessions = it }
                    providers = result.available
                    computer = result.computer
                    home = result.home
                    connected = true
                    loading = false
                    goal = result.goal
                    val incoming = result.turn
                    if (incoming != null) {
                        turn = if (incoming.question.isNotBlank()) incoming else incoming.copy(
                            question = turn?.takeIf { it.id == incoming.id }?.question ?: goal?.objective ?: "Continued session"
                        )
                    } else if (since == 0L) turn = null
                    since = result.version
                    backoff = 1000L
                } catch (e: CancellationException) { throw e }
                catch (e: Exception) {
                    if (!isActive) return@launch
                    loading = false
                    connected = false
                    if (e is Problem && e.expired) {
                        clear()
                        notice = "This device was disconnected. Pair it again."
                        return@launch
                    }
                    if (e is Problem) {
                        notice = e.message.orEmpty()
                        if (viewing.isNotBlank()) {
                            select(Screen.Sessions)
                            watch()
                            return@launch
                        }
                    }
                    delay(backoff)
                    backoff = (backoff * 2).coerceAtMost(15000)
                    since = 0
                }
            }
        }
    }

    fun refresh() {
        notice = ""
        loading = true
        watch(true)
    }

    fun navigate(to: Screen, session: Session? = null) {
        if (pending || mic != Mic.Off) return
        if (to == Screen.New) {
            cwd = selected?.cwd ?: sessions.firstOrNull()?.cwd ?: home
            provider = selected?.provider ?: providers.firstOrNull() ?: "codex"
        }
        notice = ""
        select(to, session)
        watch()
    }

    private fun select(to: Screen, session: Session? = null) {
        key = session?.key.orEmpty()
        turn = null
        goal = null
        screen = to
        loading = key.isNotEmpty()
    }

    fun send() {
        val question = draft.trim()
        if (question.isEmpty() || !canSubmit) return
        val target = if (steering) turn else null
        val previous = key
        val payload = listOf(previous, target?.id, provider, cwd, question).joinToString("\u0000")
        val id = retry?.takeIf { it.first == payload }?.second ?: Uuid.random().toString()
        retry = payload to id
        watcher?.cancel()
        draft = ""
        if (target == null) turn = Turn(id, question, busy = true)
        action {
            try {
                val sent = client!!.call(if (target == null) "send" else "steer", previous,
                    text = question, cwd = cwd, provider = provider, request = id, turn = target)
                retry = null
                if (previous.isEmpty()) key = sent.key
                screen = Screen.Turn
            } catch (e: Exception) {
                if (target == null) turn = null
                draft = question
                if (e is Problem) retry = null
                throw e
            } finally {
                watch()
            }
        }
    }

    fun changeGoal(name: String, expected: Goal, text: String = "") = action {
        watcher?.cancel()
        try {
            goal = client!!.call(name, key, text = text, expectedGoal = expected).goal
        } finally {
            watch()
        }
    }

    fun command(name: String, text: String = "", allow: Boolean = false) = action {
        client!!.call(name, key, text = text, turn = turn, allow = allow)
        if (name == "archive") {
            drafts.remove(key)
            select(Screen.Sessions)
        }
        watch()
    }

    fun dictate() {
        if (mic == Mic.Starting || mic == Mic.Transcribing) return
        voice?.cancel()
        val start = mic == Mic.Off
        mic = if (start) Mic.Starting else Mic.Transcribing
        notice = ""
        voice = scope.launch {
            try {
                if (start) {
                    device.start()
                    mic = Mic.On
                    delay(120000)
                    dictate()
                } else {
                    val audio = device.finish()
                    val text = client!!.call("dictate", recording = audio).text
                    draft = listOf(draft.trimEnd(), text).filter { it.isNotBlank() }.joinToString(" ")
                    mic = Mic.Off
                }
            } catch (e: CancellationException) { throw e }
            catch (e: Exception) {
                device.cancel()
                mic = Mic.Off
                notice = (e as? Problem)?.message ?: "Couldn’t dictate. Check the microphone and connection."
            }
        }
    }

    fun cancelVoice() {
        voice?.cancel()
        device.cancel()
        mic = Mic.Off
    }

    fun disconnect() = action {
        try { client?.call("disconnect") } finally { clear() }
    }

    private fun clear() {
        close()
        device.save("")
        client = null
        select(Screen.Pair)
        sessions = emptyList()
        connected = false
        computer = ""
        drafts.clear()
        retry = null
    }

    fun close() {
        watcher?.cancel()
        cancelVoice()
        client?.close()
    }
}
