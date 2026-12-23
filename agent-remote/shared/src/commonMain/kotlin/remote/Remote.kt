package remote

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
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlin.uuid.Uuid

enum class Screen { Pair, Home, Turn, Settings }
enum class Mic { Off, Starting, On, Appending, Transcribing }

data class Destination(val id: String, val name: String, val provider: String)

class Remote(
    private val device: Device,
    private val scope: CoroutineScope,
    private val watchAway: (String) -> Unit = {}
) {
    var screen by mutableStateOf(Screen.Pair)
    var focus = ""
    var suggestion by mutableStateOf<Result?>(null)
    var selected by mutableStateOf<Session?>(null)
        private set
    var writerConflict by mutableStateOf(false)
        private set
    val key get() = selected?.key.orEmpty()
    var destination by mutableStateOf<Destination?>(null)
        private set
    val targetProvider get() = selected?.provider ?: destination?.provider ?: provider
    private val isCodex get() = selected?.provider?.substringBefore('-') == "codex"
    var directory by mutableStateOf(Directory())
        private set
    var expanded by mutableStateOf(false)
        private set
    private var restoreLayout = true
    private val layoutWrites = Mutex()
    var providers by mutableStateOf(emptyMap<String, String>())
        private set
    private var defaultProvider by mutableStateOf("codex")
    private var preference by mutableStateOf<String?>(null)
    var provider: String
        get() = preference ?: defaultProvider
        set(value) { preference = value.takeUnless { it == defaultProvider } }
    var workspace by mutableStateOf("")
    var computer by mutableStateOf("")
    var connected by mutableStateOf(false)
    var pending by mutableStateOf(false)
    var loading by mutableStateOf(false)
    var notice by mutableStateOf("")
    var mic by mutableStateOf(Mic.Off)
        private set
    var turn by mutableStateOf<Turn?>(null)
        private set
    var shared by mutableStateOf<SharedContent?>(null)
        private set
    private val drafts = mutableMapOf<String, Draft>()
    private var client: Connection? = null
    private var watcher: Job? = null
    private var visible = false
    private var openingResult = false
    private var nextResult: String? = null
    private var voice: Job? = null
    private var retry: Pair<String, String>? = null
    val editor get() = drafts.getOrPut(key) { Draft() }
    var draft: String
        get() = editor.text
        set(value) { editor.text = value }
    val busy get() = pending || turn?.busy == true || selected?.busy == true
    val waitingForReply get() = turn?.let {
        it.busy && selected?.waiting != true && it.answer.isBlank() && it.approval == null && it.error.isBlank() &&
            !it.queued && it.steers.isEmpty() && draft.isBlank()
    } ?: (screen == Screen.Turn && loading)
    val activeTurn get() = turn?.takeIf { isCodex && it.canStop }
    val recording get() = mic == Mic.Starting || mic == Mic.On
    val canRecord get() = connected && !loading && !pending && targetProvider in providers
    val canSend get() = connected && !loading && !pending && (!busy || activeTurn != null)
    val canSubmit get() = canSend && mic == Mic.Off

    fun start(link: String) {
        val stored = device.load()
        if (link.isNotBlank()) pair(link)
        else if (stored.isNotBlank()) {
            try { connect(stored) } catch (_: Exception) { notice = "Pair this device again." }
        }
    }

    private fun connect(link: String) {
        client = Connection(device, link)
        screen = Screen.Home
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
            finally {
                pending = false
                nextResult?.let {
                    nextResult = null
                    openResult(it)
                }
            }
        }
    }

    fun pair(link: String) = action {
        val pairing = Connection(device, link.trim())
        val saved = try { pairing.pair() } finally { pairing.close() }
        device.save(saved)
        connect(saved)
    }

    private fun leaving() {
        if (key.isNotEmpty() && (turn?.busy == true || selected?.busy == true)) watchAway(key)
    }

    fun openResult(thread: String) {
        if (!thread.matches(Regex("(?:codex|claude)(?:-[a-z][a-z0-9_-]*)?:[a-f0-9-]{36}"))) return
        openThread(thread)
    }

    fun showProjects(show: Boolean) {
        val connection = client ?: return
        if (expanded == show) return
        restoreLayout = false
        expanded = show
        scope.launch {
            try {
                layoutWrites.withLock { connection.call("layout", expanded = show) }
            } catch (e: CancellationException) { throw e }
            catch (_: Exception) {
                if (client === connection && expanded == show) notice = "Couldn’t save the layout for other devices."
            }
        }
    }

    fun openRecent(session: Session) {
        if (canSubmit && shared == null) openThread(session.key)
    }

    fun startProject(project: Project, agent: String) {
        if (!canSubmit || agent !in providers) return
        notice = ""
        destination = Destination(project.id, project.name, agent)
    }

    private fun openThread(thread: String) {
        if (client == null) return
        if (pending) {
            nextResult = thread
            return
        }
        if (thread != key) leaving()
        cancelVoice()
        reset()
        notice = ""
        removeShared()
        openingResult = !visible
        focus = thread
        selected = Session(thread)
        screen = Screen.Turn
        loading = true
        watch(true)
    }

    fun removeShared() {
        shared = null
        retry = null
    }

    fun share(read: suspend () -> SharedContent) {
        if (pending || client == null) {
            notice = "Connect first and share again."
            return
        }
        leaving()
        cancelVoice()
        watcher?.cancel()
        reset()
        removeShared()
        action {
            try {
                shared = read()
            } catch (e: CancellationException) {
                throw e
            } catch (e: IllegalArgumentException) {
                throw Problem(e.message.orEmpty())
            } catch (_: Exception) {
                throw Problem("Couldn’t read that file. Try sharing it again.")
            } finally {
                watch()
            }
        }
    }

    fun visibility(active: Boolean) {
        if (active == visible) return
        visible = active
        if (active) {
            restoreLayout = true
            if (screen == Screen.Turn && connected && !loading && !busy && !openingResult && draft.isBlank()) reset()
            openingResult = false
            watch()
        } else {
            leaving()
            watcher?.cancel()
            if (mic != Mic.Off) cancelVoice()
        }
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
                    selected = result.session
                    result.home?.let { directory = it }
                    if (restoreLayout && result.expanded != null) {
                        if (!layoutWrites.isLocked) expanded = result.expanded
                        restoreLayout = false
                    }
                    providers = result.available
                    defaultProvider = result.defaultProvider
                    computer = result.computer
                    workspace = result.workspace
                    connected = true
                    loading = false
                    if (result.turn != null || since == 0L) turn = result.turn
                    since = result.version
                    backoff = 1000L
                } catch (e: CancellationException) { throw e }
                catch (e: Exception) {
                    if (!isActive) return@launch
                    loading = false
                    connected = false
                    if (e is Problem && e.status == 401) {
                        clear()
                        notice = "This device was disconnected. Pair it again."
                        return@launch
                    }
                    if (e is Problem && e.status == 404 && viewing.isNotBlank()) {
                        notice = e.message.orEmpty()
                        reset()
                        watch()
                        return@launch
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

    fun home() {
        if (pending) return
        leaving()
        cancelVoice()
        if (screen == Screen.Turn) removeShared()
        notice = ""
        reset()
        watch()
    }

    fun settings() {
        if (pending) return
        cancelVoice()
        screen = Screen.Settings
    }

    private fun reset() {
        destination = null
        selected = null
        suggestion = null
        writerConflict = false
        turn = null
        screen = Screen.Home
        loading = false
    }

    fun send(queue: Boolean = false, choice: String = "") {
        val question = draft.trim()
        if (question.isEmpty() || !canSubmit) return
        val target = activeTurn
        if (queue && target == null) return
        val method = when {
            queue -> "queue"
            target != null -> "steer"
            else -> "send"
        }
        suggestion = null
        val previous = key
        val project = destination?.id
        val agent = targetProvider
        val payload = listOf(method, previous, target?.id, agent, project, question, choice).joinToString("\u0000")
        val id = retry?.takeIf { it.first == payload }?.second ?: Uuid.random().toString()
        retry = payload to id
        watcher?.cancel()
        val previousTurn = turn
        if (target == null) turn = null
        action {
            try {
                val connection = client!!
                val sent = try {
                    connection.call(method, previous, text = question, provider = agent, project = project,
                        request = id, turn = target, focus = focus, choice = choice, shared = shared)
                } catch (e: CancellationException) { throw e }
                catch (e: Problem) { throw e }
                catch (_: Exception) {
                    delay(750)
                    connection.call("receipt", request = id)
                }
                retry = null
                if (sent.summary.isNotBlank() || sent.choices.isNotEmpty()) {
                    turn = previousTurn
                    if (sent.summary.isNotBlank()) draft = ""
                    suggestion = sent
                    return@action
                }
                val session = sent.session ?: throw Problem("Thread unavailable. Try again.")
                draft = ""
                destination = null
                selected = session
                focus = session.key
                if (sent.turn != null) turn = sent.turn
                loading = turn == null
                if (sent.turn != null && !sent.inspect) draft = sent.text
                else removeShared()
                writerConflict = sent.writerConflict
                screen = Screen.Turn
                if (!visible) leaving()
            } catch (e: Exception) {
                turn = previousTurn
                if (e is Problem) retry = null
                throw e
            } finally {
                watch()
            }
        }
    }

    fun command(name: String, allow: Boolean = false) = action {
        client!!.call(name, key, turn = turn, allow = allow)
        watch()
    }

    fun level() = if (mic == Mic.On) device.level() else 0f

    fun listen() {
        if (!visible || !canRecord || mic != Mic.Off) return
        mic = Mic.Starting
        record {
            device.start()
            mic = Mic.On
            delay(120000)
            cancelVoice()
            notice = "Recording timed out. Nothing was sent."
        }
    }

    fun finish(queue: Boolean = false, review: Boolean = false) {
        if (mic != Mic.On) return
        val target = activeTurn?.id
        mic = if (review) Mic.Appending else Mic.Transcribing
        record {
            val audio = device.finish()
            val text = client!!.call("dictate", recording = audio).text.trim()
            mic = Mic.Off
            if (!visible) return@record
            if (text.isBlank()) {
                notice = "No speech detected."
                return@record
            }
            val body = editor.input.text.toString().trimEnd()
            val combined = if (body.isEmpty()) text else "$body $text"
            editor.input.setTextAndPlaceCursorAtEnd("$combined ")
            if (!review) {
                if (target == activeTurn?.id) send(queue)
                else notice = "The turn changed. Review before sending."
            }
        }
    }

    private fun record(block: suspend () -> Unit) {
        voice?.cancel()
        notice = ""
        voice = scope.launch {
            try {
                block()
            } catch (e: CancellationException) { throw e }
            catch (e: Exception) {
                cancelVoice()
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
        reset()
        screen = Screen.Pair
        connected = false
        computer = ""
        focus = ""
        directory = Directory()
        expanded = false
        restoreLayout = true
        preference = null
        drafts.clear()
        removeShared()
    }

    fun close() {
        watcher?.cancel()
        cancelVoice()
        client?.close()
    }
}
