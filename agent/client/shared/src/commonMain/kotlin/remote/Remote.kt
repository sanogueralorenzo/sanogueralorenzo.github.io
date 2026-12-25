package remote

import androidx.compose.runtime.*
import androidx.compose.foundation.text.input.setTextAndPlaceCursorAtEnd
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.collectLatest
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import remote.composer.Draft
import remote.composer.Mic
import remote.composer.Voice

enum class Screen { Pair, Chat, Settings }

class Remote(
    private val device: Device,
    private val scope: CoroutineScope,
    private val watchAway: (String) -> Unit = {}
) {
    var screen by mutableStateOf(Screen.Pair)
        private set
    var notice by mutableStateOf("")
    var computer by mutableStateOf("")
        private set
    var items by mutableStateOf(listOf<Exchange>())
        private set
    val viewed get() = items.filter { it.active }.map { it.id }
    var jump by mutableStateOf("")
    var target by mutableStateOf<Exchange?>(null)
    val steering get() = target?.active == true
    private var client by mutableStateOf<Connection?>(null)
    val usesTailscale get() = client?.tailscale == true
    private var watcher: Job? = null
    internal var visible by mutableStateOf(false)
        private set
    private var linkState by mutableStateOf(LinkState.Offline)
    val connected get() = linkState == LinkState.Online
    val loading get() = linkState == LinkState.Connecting
    internal val checkTailscale get() = linkState == LinkState.CheckTailscale
    var pending by mutableStateOf(false)
        private set
    val voice = Voice(device, scope) { notice = it }
    private var picking by mutableStateOf(false)
    internal val cameraAvailable get() = device.cameraAvailable
    internal val editor = Draft()
    private var saving: Job? = null
    private fun saveDraft() {
        try { device.draft = editor.text }
        catch (_: Exception) { notice = "Couldn’t save the draft on this device." }
    }
    val canSend get() = connected && !pending && !picking
    val canSubmit get() = canSend && voice.state == Mic.Off
    val canRecord get() = visible && canSubmit
    val canAttach get() = canSubmit

    fun start(link: String) {
        val stored = device.load()
        if (link.isBlank() && stored.isNotBlank()) {
            try { editor.input.setTextAndPlaceCursorAtEnd(device.draft) }
            catch (_: Exception) { notice = "Couldn’t restore the draft on this device." }
        }
        saving = scope.launch {
            snapshotFlow { editor.text }.collectLatest {
                delay(350)
                if (client != null) saveDraft()
            }
        }
        if (link.isNotBlank()) pair(link)
        else if (stored.isNotBlank()) {
            try { connect(stored) } catch (_: Exception) { notice = "Pair this device again." }
        }
    }

    private fun connect(link: String) {
        client = Connection(device, link)
        screen = Screen.Chat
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
        val saved = Connection(device, link.trim()).pair()
        val stored = try {
            device.save(saved)
            device.load() == saved
        } catch (_: Exception) { false }
        connect(saved)
        if (!stored) notice = "Connected for now. This device couldn’t save the pairing."
    }

    fun openResult(id: String) {
        if (client != null) {
            screen = Screen.Chat
            jump = id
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
        voice.cancel()
        screen = Screen.Chat
        action {
            try { editor.attach(read()) }
            catch (e: IllegalArgumentException) { throw Problem(e.message.orEmpty()) }
        }
    }

    fun visibility(active: Boolean) {
        if (active == visible) return
        visible = active
        if (active) watch() else {
            if (client != null) saveDraft()
            items.filter { it.active }.forEach { watchAway(it.id) }
            watcher?.cancel()
            voice.cancel()
        }
    }

    private fun watch() {
        if (!visible) return
        watcher?.cancel()
        val connection = client ?: return
        linkState = LinkState.Connecting
        watcher = scope.launch {
            try {
                connection.updates("", keepTrying = { true }, onRetry = { cause, silent ->
                    linkState = when {
                        silent -> LinkState.Connecting
                        connection.tailscale && cause !is Problem -> LinkState.CheckTailscale
                        else -> LinkState.Offline
                    }
                }).collect { result ->
                    if (!isActive) return@collect
                    linkState = LinkState.Online
                    if (result.reset) {
                        computer = result.computer
                        items = result.items
                    } else {
                        val next = items.associateByTo(linkedMapOf()) { it.id }
                        result.removed.forEach { next.remove(it) }
                        result.items.forEach { next[it.id] = it }
                        items = next.values.toList()
                    }
                    if (steering && items.none { it.id == target?.id && it.active }) {
                        target = null
                        notice = "That task ended. Review your draft before sending."
                    }
                }
            } catch (e: CancellationException) {
                throw e
            } catch (e: Problem) {
                if (e.status == 401) clear()
                linkState = LinkState.Offline
                notice = e.message.orEmpty()
            }
        }
    }

    fun refresh() {
        notice = ""
        watch()
    }

    val canGoBack get() = screen == Screen.Settings || target != null || voice.state != Mic.Off

    fun back() {
        when {
            voice.state != Mic.Off -> voice.cancel()
            screen == Screen.Settings -> home()
            else -> target = null
        }
    }

    fun home() { screen = Screen.Chat }

    fun settings() {
        if (pending) return
        voice.cancel()
        screen = Screen.Settings
    }

    internal fun send() {
        if (!canSubmit) return
        val connection = client ?: return
        val message = editor.prepare(target, steering) ?: return
        action {
            message.deliver(connection)
            editor.clear()
            saveDraft()
            target = null
            if (visible) jump = message.id else watchAway(message.id)
        }
    }

    fun control(name: String, item: Exchange) = action {
        val result = client?.call(name, item.id) ?: return@action
        if (name == "suggest") {
            if (result.text.isBlank()) notice = "No suggestion available."
            else {
                target = item
                editor.input.setTextAndPlaceCursorAtEnd(result.text)
            }
        }
    }

    fun finish(review: Boolean = false) {
        val connection = client ?: return
        val original = target
        voice.finish(connection, review) transcript@{ text ->
            if (!visible) return@transcript
            editor.appendSpeech(text)
            if (!review && original == target) send()
        }
    }

    fun disconnect() = action {
        try { client?.call("disconnect") } finally { clear() }
    }

    private fun clear() {
        watcher?.cancel()
        voice.cancel()
        client?.close()
        device.save("")
        client = null
        screen = Screen.Pair
        linkState = LinkState.Offline
        items = emptyList()
        target = null
        jump = ""
        editor.clear()
        saveDraft()
    }

    fun close() {
        saving?.cancel()
        if (client != null) saveDraft()
        watcher?.cancel()
        voice.cancel()
        client?.close()
    }
}
