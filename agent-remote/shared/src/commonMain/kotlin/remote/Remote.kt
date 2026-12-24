package remote

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.put
import remote.composer.Voice
import remote.composer.Mic
import remote.composer.Outgoing

enum class Screen { Pair, Home, Turn, Settings }

data class Destination(val id: String, val name: String, val provider: String)

class Remote(
    private val device: Device,
    private val scope: CoroutineScope,
    private val watchAway: (String) -> Unit = {}
) {
    var screen by mutableStateOf(Screen.Pair)
        private set
    var focus = ""
    var suggestion by mutableStateOf<HostReply?>(null)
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
    internal var expanded by mutableStateOf(false)
    internal var recentHours by mutableIntStateOf(device.recentHours.takeIf { it in recentWindows } ?: 12)
        private set

    internal fun setRecentWindow(hours: Int) {
        device.recentHours = hours
        recentHours = hours
    }

    var providers by mutableStateOf(emptyMap<String, String>())
        private set
    private var defaultProvider by mutableStateOf("codex")
    private var preference by mutableStateOf<String?>(null)
    var provider: String
        get() = preference ?: defaultProvider
        set(value) { preference = value.takeUnless { it == defaultProvider } }
    var workspace by mutableStateOf("")
        private set
    var computer by mutableStateOf("")
        private set
    var connected by mutableStateOf(false)
        private set
    var pending by mutableStateOf(false)
        private set
    var loading by mutableStateOf(false)
        private set
    internal var checkTailscale by mutableStateOf(false)
        private set
    var notice by mutableStateOf("")
    val voice = Voice(device, scope) { notice = it }
    var turn by mutableStateOf<Turn?>(null)
        private set
    val shared get() = editor.shared
    private var picking by mutableStateOf(false)
    internal val cameraAvailable get() = device.cameraAvailable
    internal val canAttach get() = canPickProject && targetProvider in providers && targetProvider.substringBefore('-') == "codex"
    private val drafts = mutableMapOf<String, Draft>()
    private var client by mutableStateOf<Connection?>(null)
    val usesTailscale get() = client?.tailscale == true
    private var watcher: Job? = null
    private var results: Job? = null
    private var homeVersion = 0L
    internal var visible by mutableStateOf(false)
        private set
    private var openingResult = false
    private var nextResult: String? = null
    private var retry: Outgoing? = null
    val editor get() = drafts.getOrPut(key) { Draft() }
    private val busy get() = pending || turn?.busy == true || selected?.busy == true
    internal var sending by mutableStateOf<Turn?>(null)
        private set
    val activeTurn get() = turn?.takeIf { isCodex && it.canStop }
    private val ready get() = connected && !loading && !pending && !picking
    val canRecord get() = visible && ready && targetProvider in providers
    val canSend get() = ready && (!busy || activeTurn != null)
    val canSubmit get() = canSend && voice.state == Mic.Off
    val canOpenRecent get() = canSubmit && shared == null

    fun start(link: String) {
        val stored = device.load()
        if (link.isNotBlank()) pair(link)
        else if (stored.isNotBlank()) {
            try { connect(stored) } catch (_: Exception) { notice = "Pair this device again." }
        }
    }

    private fun connect(link: String) {
        homeVersion = 0L
        client = Connection(device, link)
        results = scope.launch {
            resultUpdates.collect {
                if (visible && onHome && !pending) watch()
            }
        }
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
        val saved = try {
            pairing.pair()
        } catch (e: Exception) {
            if (e is CancellationException || e is Problem || !pairing.tailscale) throw e
            throw Problem("Can’t reach your computer. Check Tailscale on both devices and try again.")
        } finally { pairing.close() }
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

    internal val canPickProject get() = ready && voice.state == Mic.Off && providers.isNotEmpty()

    internal suspend fun loadProjects() {
        val connection = client ?: return
        try {
            connection.call("sync").home?.let { directory = it }
        } catch (e: CancellationException) {
            throw e
        } catch (_: Exception) {
            notice = "Couldn’t load projects. Try again."
        }
    }

    internal fun canStart(agent: String) = canPickProject && agent in providers &&
        (drafts[""]?.shared == null || agent.substringBefore('-') == "codex")

    internal fun startProject(project: Project, agent: String) {
        if (!canStart(agent)) return
        if (screen == Screen.Turn) home()
        notice = ""
        destination = Destination(project.id, project.name, agent)
    }

    fun openRecent(session: Session) {
        if (canOpenRecent) openThread(session.key)
    }

    private fun openThread(thread: String) {
        if (client == null) return
        if (pending) {
            nextResult = thread
            return
        }
        if (thread != key) leaving()
        voice.cancel()
        reset()
        notice = ""
        openingResult = !visible
        focus = thread
        selected = Session(thread)
        screen = Screen.Turn
        loading = true
        watch(true)
    }

    fun removeShared() {
        editor.shared = null
        retry = null
    }

    internal fun recordAudio() {
        if (!canAttach) return
        val draft = editor
        voice.start { clip ->
            draft.shared = clip
            retry = null
        }
    }

    internal fun pick(source: Attachment) {
        if (!canAttach) return
        val draft = editor
        picking = true
        notice = ""
        scope.launch {
            try {
                val content = device.pick(source) ?: return@launch
                if (draft === editor) {
                    draft.shared = content
                    retry = null
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: IllegalArgumentException) {
                notice = e.message.orEmpty()
            } catch (_: Exception) {
                notice = "Couldn’t open the attachment. Try again."
            } finally {
                picking = false
            }
        }
    }

    fun share(read: suspend () -> SharedContent) {
        if (pending || client == null) {
            notice = "Connect first and share again."
            return
        }
        leaving()
        voice.cancel()
        watcher?.cancel()
        reset()
        removeShared()
        action {
            try {
                editor.shared = read()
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
            if (screen == Screen.Turn && connected && !loading && !busy && !openingResult && !picking && editor.empty) reset()
            openingResult = false
            if (sending == null) watch(force = true)
        } else {
            expanded = false
            checkTailscale = false
            leaving()
            watcher?.cancel()
            voice.cancel()
        }
    }

    private fun watch(force: Boolean = false) {
        if (!visible) return
        watcher?.cancel()
        val connection = client ?: return
        val viewing = key
        if (!connected) loading = true
        watcher = scope.launch {
            var since = 0L
            val slow = if (connection.tailscale && (!connected || force)) launch {
                delay(1800)
                checkTailscale = true
            } else null
            try {
                while (isActive) {
                    val result = retryRead(keepTrying = viewing.isNotEmpty() && busy, onRetry = {
                        slow?.cancel()
                        checkTailscale = connection.tailscale && it !is Problem
                        connected = false
                        loading = true
                        since = 0
                    }) {
                        connection.call("sync", viewing) {
                            if (viewing.isEmpty()) put("homeVersion", homeVersion)
                            else if (since != 0L) put("since", since)
                            else if (force) put("force", true)
                        }
                    }
                    if (!isActive) return@launch
                    slow?.cancel()
                    checkTailscale = false
                    applySync(result, initial = since == 0L)
                    if (viewing.isEmpty()) {
                        homeVersion = result.version
                        return@launch
                    }
                    if (turn?.busy != true && selected?.busy != true) return@launch
                    since = result.version
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (!isActive) return@launch
                connected = false
                loading = false
                checkTailscale = connection.tailscale && e !is Problem
                if (e is Problem && e.status == 401) {
                    clear()
                    notice = "This device was disconnected. Pair it again."
                } else if (e is Problem && e.status == 404 && viewing.isNotBlank()) {
                    notice = e.message.orEmpty()
                    reset()
                    watch()
                }
            } finally { slow?.cancel() }
        }
    }

    private fun applySync(result: HostReply, initial: Boolean) {
        selected = result.session
        result.home?.let { directory = it }
        providers = result.available
        defaultProvider = result.defaultProvider
        computer = result.computer
        workspace = result.workspace
        connected = true
        loading = false
        if (initial || result.turn != null || result.session?.busy != true) {
            turn = if (result.append) result.turn?.copy(answer = turn?.answer.orEmpty() + result.turn.answer)
            else result.turn
        }
    }

    fun refresh() {
        notice = ""
        checkTailscale = false
        loading = true
        watch(true)
    }

    val onHome get() = screen == Screen.Home && destination == null && sending == null
    val canGoBack get() = screen != Screen.Pair && (!onHome || expanded || suggestion != null || voice.state != Mic.Off)

    fun back() {
        when {
            suggestion != null -> suggestion = null
            voice.state != Mic.Off -> voice.cancel()
            onHome && expanded -> expanded = false
            else -> home()
        }
    }

    fun home() {
        if (pending) return
        leaving()
        voice.cancel()
        notice = ""
        reset()
        watch()
    }

    fun settings() {
        if (pending) return
        voice.cancel()
        screen = Screen.Settings
    }

    private fun reset() {
        expanded = false
        if (drafts[key]?.empty == true) drafts.remove(key)
        destination = null
        selected = null
        suggestion = null
        writerConflict = false
        turn = null
        screen = Screen.Home
        loading = false
    }

    fun send(queue: Boolean = false, choice: String = "") {
        val question = editor.text.trim()
        if (question.isEmpty() || !canSubmit) return
        val target = activeTurn
        if (queue && target == null) return
        val connection = client ?: return
        val message = Outgoing(
            key = key, text = question, provider = targetProvider, project = destination?.id,
            focus = focus, choice = choice, shared = shared, turn = target?.id, queue = queue
        )
        val outgoing = retry?.takeIf { it == message } ?: message
        retry = outgoing
        suggestion = null
        watcher?.cancel()
        sending = outgoing.preview(target)
        action {
            try {
                val sent = outgoing.deliver(connection)
                retry = null
                if (sent.summary.isNotBlank() || sent.choices.isNotEmpty()) {
                    if (sent.summary.isNotBlank()) editor.text = ""
                    suggestion = sent
                    return@action
                }
                val session = sent.session ?: throw Problem("Thread unavailable. Try again.")
                editor.text = ""
                editor.shared = null
                destination = null
                selected = session
                focus = session.key
                turn = sent.turn ?: sending
                if (sent.turn != null && !sent.inspect) {
                    editor.text = sent.text
                    editor.shared = message.shared
                }
                writerConflict = sent.writerConflict
                screen = Screen.Turn
                if (!visible) leaving()
            } catch (e: Exception) {
                if (e is Problem) retry = null
                throw e
            } finally {
                sending = null
                watch()
            }
        }
    }

    fun command(name: String, allow: Boolean = false) = action {
        val connection = client ?: return@action
        val current = turn ?: return@action
        connection.call(name, key) {
            if (name == "approve") {
                put("approvalId", current.approvalId)
                put("allow", allow)
            } else put("turn", current.id)
        }
        watch()
    }

    fun finish(queue: Boolean = false, review: Boolean = false) {
        val connection = client ?: return
        val target = activeTurn?.id
        voice.finish(connection, review) transcript@{ text ->
            if (!visible) return@transcript
            editor.appendSpeech(text)
            if (!review) {
                if (target == activeTurn?.id) send(queue)
                else notice = "The turn changed. Review before sending."
            }
        }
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
        checkTailscale = false
        connected = false
        computer = ""
        workspace = ""
        providers = emptyMap()
        defaultProvider = "codex"
        focus = ""
        directory = Directory()
        preference = null
        drafts.clear()
        retry = null
    }

    fun close() {
        results?.cancel()
        watcher?.cancel()
        voice.cancel()
        client?.close()
    }
}
