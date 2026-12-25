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
import kotlinx.serialization.json.JsonObjectBuilder
import remote.composer.Draft
import remote.composer.Mic
import remote.composer.Voice

enum class Screen { Pair, Home, Turn, Settings }

data class Destination(val id: String, val name: String, val provider: String)

class Remote(
    private val device: Device,
    private val scope: CoroutineScope,
    private val watchAway: (String) -> Unit = {}
) {
    var screen by mutableStateOf(Screen.Pair)
        private set
    var selected by mutableStateOf<Session?>(null)
        private set
    val key get() = selected?.key.orEmpty()
    var destination by mutableStateOf<Destination?>(null)
        private set
    val targetProvider get() = selected?.provider ?: destination?.provider ?: provider
    var directory by mutableStateOf(Directory())
        private set
    internal var expanded by mutableStateOf(false)
    internal var recentHours by mutableIntStateOf(device.recentHours.takeIf { it in recentWindows } ?: 12)
        private set

    internal var host by mutableStateOf(HostInfo())
        private set
    val providers get() = host.providers
    private var preference by mutableStateOf<String?>(null)
    val provider get() = preference ?: host.defaultProvider

    private var client by mutableStateOf<Connection?>(null)
    val usesTailscale get() = client?.tailscale == true
    private var watcher: Job? = null
    private var homeVersion = 0L
    internal var visible by mutableStateOf(false)
        private set
    private var nextResult: String? = null
    private var linkState by mutableStateOf(LinkState.Offline)
    val connected get() = linkState == LinkState.Online || linkState == LinkState.OpeningThread
    val loading get() = linkState == LinkState.Connecting || linkState == LinkState.OpeningThread
    internal val checkTailscale get() = linkState == LinkState.CheckTailscale
    var pending by mutableStateOf(false)
        private set
    var notice by mutableStateOf("")

    val voice = Voice(device, scope) { notice = it }
    var turn by mutableStateOf<Turn?>(null)
        private set
    internal var goal by mutableStateOf<Goal?>(null)
        private set
    internal var recovery by mutableStateOf<QueuedMessage?>(null)
        private set
    internal var goalDetails by mutableStateOf<Goal?>(null)
    private var picking by mutableStateOf(false)
    internal val cameraAvailable get() = device.cameraAvailable
    internal val canAttach get() = canPickProject && targetProvider in providers && targetProvider.isCodex
    private val drafts = mutableMapOf<String, Draft>()
    internal val editor get() = drafts.getOrPut(key) { Draft() }
    private val working get() = turn?.busy == true || selected?.busy == true
    internal var sending by mutableStateOf<Turn?>(null)
        private set
    internal val displayedTurn get() = sending ?: turn
    val activeTurn get() = turn?.takeIf { targetProvider.isCodex && it.canStop }
    private val ready get() = linkState == LinkState.Online && !pending && !picking
    val canRecord get() = visible && ready && targetProvider in providers
    val canSend get() = ready && (!working || activeTurn != null)
    val canSubmit get() = canSend && voice.state == Mic.Off
    internal val canPickProject get() = ready && voice.state == Mic.Off && providers.isNotEmpty()
    val canOpenRecent get() = canSubmit && editor.shared == null

    internal fun setRecentWindow(hours: Int) {
        device.recentHours = hours
        recentHours = hours
    }

    internal fun selectProvider(id: String) {
        preference = id.takeUnless { it == host.defaultProvider }
    }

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
        val saved = Connection(device, link.trim()).pair()
        device.save(saved)
        connect(saved)
    }

    private fun leaving() {
        if (key.isNotEmpty() && working) watchAway(key)
    }

    fun openResult(thread: String) {
        if (!thread.matches(Regex("(?:codex|claude)(?:-[a-z][a-z0-9_-]*)?:[a-f0-9-]{36}"))) return
        openThread(thread)
    }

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
        (drafts[""]?.shared == null || agent.isCodex)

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
        if (connected) linkState = LinkState.OpeningThread
        watch(true)
    }

    internal fun pick(source: Attachment) {
        if (!canAttach) return
        val draft = editor
        picking = true
        notice = ""
        scope.launch {
            try {
                val content = device.pick(source) ?: return@launch
                if (draft === editor) draft.attach(content)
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
        editor.attach(null)
        action {
            try {
                editor.attach(read())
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
        if (!connected) linkState = LinkState.Connecting

        fun disconnected(cause: Throwable, silent: Boolean) {
            linkState = when {
                silent -> LinkState.Connecting
                connection.tailscale && cause !is Problem -> LinkState.CheckTailscale
                else -> LinkState.Offline
            }
        }

        watcher = scope.launch {
            var watching = false
            try {
                connection.updates(viewing, homeVersion, force,
                    keepTrying = { watching || viewing.isNotEmpty() && (working || pending) },
                    onRetry = ::disconnected
                ).collect { result ->
                    if (!isActive) return@collect
                    watching = result.watching
                    applySync(result)
                    if (viewing.isEmpty()) homeVersion = result.version
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                if (!isActive) return@launch
                disconnected(e, false)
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
        host = result.host
        linkState = LinkState.Online
        if (goalDetails != result.goal) goalDetails = null
        recovery = result.recovery
        goal = result.goal
        turn = result.turn
    }

    fun refresh() {
        notice = ""
        watch(true)
    }

    val onHome get() = screen == Screen.Home && destination == null && sending == null
    val canGoBack get() = screen != Screen.Pair && (!onHome || expanded || voice.state != Mic.Off)

    fun back() {
        when {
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
        goalDetails = null
        if (session?.key != key) {
            goal = null
            recovery = null
        }
        selected = session
        screen = if (session == null) Screen.Home else Screen.Turn
        if (device.openThread != key) device.openThread = key
    }

    private fun reset(session: Session? = null) {
        expanded = false
        if (drafts[key]?.empty == true) drafts.remove(key)
        destination = null
        select(session)
        turn = null
        if (linkState == LinkState.OpeningThread) linkState = LinkState.Online
    }

    internal fun send() {
        if (!canSubmit) return
        val connection = client ?: return
        val draft = editor
        val message = draft.prepare(key, targetProvider, destination?.id, goal) ?: return
        val target = activeTurn
        watcher?.cancel()
        sending = message.preview(turn, target)
        action {
            try {
                val sent = draft.deliver(message, connection, target?.id)
                val session = sent.session ?: throw Problem("Thread unavailable. Try again.")
                draft.clear()
                destination = null
                select(session)
                goalDetails = sent.goal
                turn = sending
                if (!visible) leaving()
            } finally {
                sending = null
                watch()
            }
        }
    }

    internal fun turnAction(name: String, fields: JsonObjectBuilder.() -> Unit) = action {
        val connection = client ?: return@action
        try {
            connection.call(name, key, fields)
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
        linkState = LinkState.Offline
        host = HostInfo()
        directory = Directory()
        preference = null
        drafts.clear()
    }

    fun close() {
        watcher?.cancel()
        voice.cancel()
        client?.close()
    }
}
