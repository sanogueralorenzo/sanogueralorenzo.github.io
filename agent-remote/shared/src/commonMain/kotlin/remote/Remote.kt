package remote

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.encodeToJsonElement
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
    internal var goal by mutableStateOf<Goal?>(null)
        private set
    val shared get() = editor.shared
    private var picking by mutableStateOf(false)
    internal val cameraAvailable get() = device.cameraAvailable
    internal val canAttach get() = canPickProject && targetProvider in providers && targetProvider.substringBefore('-') == "codex"
    private val drafts = mutableMapOf<String, Draft>()
    private var client by mutableStateOf<Connection?>(null)
    val usesTailscale get() = client?.tailscale == true
    private var watcher: Job? = null
    private var homeVersion = 0L
    internal var visible by mutableStateOf(false)
        private set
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
            try { connect(stored, device.openThread) } catch (_: Exception) { notice = "Pair this device again." }
        }
    }

    private fun connect(link: String, thread: String = "") {
        homeVersion = 0L
        client = Connection(device, link)
        select(if (thread.isEmpty()) null else Session(thread))
        watch(force = thread.isNotEmpty())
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
            connection.call("home").home?.let { directory = it }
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
        if (screen == Screen.Turn) {
            leaving()
            reset()
        }
        watcher?.cancel()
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
        reset(Session(thread))
        notice = ""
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
            if (sending == null) watch(force = true)
        } else {
            expanded = false
            leaving()
            watcher?.cancel()
            voice.cancel()
        }
    }

    private fun watch(force: Boolean = false) {
        if (!visible) return
        watcher?.cancel()
        if (screen == Screen.Settings || destination != null && connected) return
        val connection = client ?: return
        val viewing = key
        if (!connected) {
            loading = true
            checkTailscale = connection.tailscale
        }
        watcher = scope.launch {
            try {
                connection.updates(viewing, homeVersion, force, keepTrying = { viewing.isNotEmpty() && busy },
                    onRetry = {
                        checkTailscale = connection.tailscale && it !is Problem
                        connected = false
                        loading = true
                    }).collect { result ->
                    if (!isActive) return@collect
                    applySync(result)
                    if (viewing.isEmpty()) homeVersion = result.version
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
            }
        }
    }

    private fun applySync(result: HostReply) {
        selected = result.session
        result.home?.let { directory = it }
        providers = result.available
        defaultProvider = result.defaultProvider
        computer = result.computer
        workspace = result.workspace
        connected = true
        loading = false
        if (result.append) {
            turn = result.turn?.copy(answer = turn?.answer.orEmpty() + result.turn.answer, queue = turn?.queue.orEmpty())
        } else {
            goal = result.goal
            turn = result.turn
        }
    }

    fun refresh() {
        notice = ""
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
        watcher?.cancel()
        screen = Screen.Settings
    }

    private fun select(session: Session?) {
        if (session?.key != key) goal = null
        selected = session
        screen = if (session == null) Screen.Home else Screen.Turn
        if (session != null) focus = session.key
        if (device.openThread != key) device.openThread = key
    }

    private fun reset(session: Session? = null) {
        expanded = false
        if (drafts[key]?.empty == true) drafts.remove(key)
        destination = null
        select(session)
        suggestion = null
        writerConflict = false
        turn = null
        loading = false
    }

    internal fun send(choice: String = "") {
        val question = editor.text.trim()
        if (question.isEmpty() || !canSubmit) return
        val target = activeTurn
        val connection = client ?: return
        val message = Outgoing(
            key = key, text = question, provider = targetProvider, project = destination?.id,
            focus = focus, choice = choice, shared = shared, turn = target?.id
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
                val transferDraft = sent.turn != null && !sent.inspect
                val keepBoth = transferDraft && drafts[session.key]?.empty == false
                if (!keepBoth) {
                    editor.text = ""
                    editor.shared = null
                }
                destination = null
                select(session)
                turn = sent.turn ?: sending
                if (keepBoth) {
                    notice = "This thread already has a draft. Your new message is still on Home."
                } else if (transferDraft) {
                    editor.text = sent.text
                    editor.shared = message.shared
                }
                writerConflict = sent.writerConflict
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
        val current = turn ?: return@action
        client?.call(name, key) {
            if (name == "approve") {
                put("approvalId", current.approvalId)
                put("allow", allow)
            } else put("turn", current.id)
        }
    }

    internal fun changeQueue(name: String, message: QueuedMessage, text: String? = null, onSuccess: () -> Unit = {}) = action {
        val current = turn ?: throw Problem("That message is no longer queued.")
        try {
            client?.call(name, key) {
                put("turn", current.id)
                put("queuedId", message.id)
                put("expectedText", message.text)
                if (text != null) put("text", text)
            } ?: return@action
            onSuccess()
        } finally {
            if (current.stopped) watch(true)
        }
    }

    internal fun changeGoal(name: String, expected: Goal, text: String? = null, onSuccess: () -> Unit = {}) = action {
        try {
            client?.call(name, key) {
                put("expectedGoal", Json.encodeToJsonElement(expected))
                if (text != null) put("text", text)
            } ?: return@action
            onSuccess()
        } finally {
            if (turn?.busy != true) watch(true)
        }
    }

    fun finish(review: Boolean = false) {
        val connection = client ?: return
        val target = activeTurn?.id
        voice.finish(connection, review) transcript@{ text ->
            if (!visible) return@transcript
            editor.appendSpeech(text)
            if (!review) {
                if (target == activeTurn?.id) send()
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
        watcher?.cancel()
        voice.cancel()
        client?.close()
    }
}
