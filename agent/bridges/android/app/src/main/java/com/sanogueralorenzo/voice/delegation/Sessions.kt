package com.sanogueralorenzo.voice.delegation

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.util.Base64
import android.webkit.JavascriptInterface
import android.webkit.PermissionRequest
import android.webkit.ValueCallback
import android.webkit.WebChromeClient
import android.webkit.WebResourceRequest
import android.webkit.WebResourceResponse
import android.webkit.WebView
import android.webkit.WebViewClient
import androidx.core.net.toUri
import android.widget.Toast
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.platform.LocalContext
import java.io.FilterInputStream
import java.util.concurrent.ConcurrentHashMap
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.Call
import okhttp3.Callback
import okhttp3.Response
import java.io.IOException
import org.json.JSONObject

private class Transport(
    private val context: Context,
    private val host: Host,
    private val onDialog: (Boolean) -> Unit,
    private val onPreview: (HtmlPreview) -> Unit
) : WebViewClient() {
    private val calls = ConcurrentHashMap<String, Call>()
    private val policy = "default-src 'self'; img-src 'self' blob: data: https:; media-src 'self' blob: https:; object-src 'none'; frame-src 'none'; base-uri 'none'"
    private val file = Regex("/files/[a-f0-9-]{36}")

    @JavascriptInterface
    fun dialog(open: Boolean) {
        browser.post { onDialog(open) }
    }

    @JavascriptInterface
    fun preview(name: String, html: String) {
        val page = HtmlPreview(name, Base64.encodeToString(html.encodeToByteArray(), Base64.NO_WRAP))
        browser.post { onPreview(page) }
    }

    @JavascriptInterface
    fun prepare(id: String, content: String, mime: String, shorten: Boolean) {
        calls[id] = if (mime == "application/json") host.post("api", content.encodeToByteArray())
        else host.post("dictate", Base64.decode(content, Base64.DEFAULT), mime, shorten)
    }

    private lateinit var browser: WebView

    fun attach(view: WebView) {
        browser = view
        view.webViewClient = this
        view.addJavascriptInterface(this, "AgentAndroid")
    }

    @JavascriptInterface
    fun subscribe(id: String) {
        val call = calls[id] ?: return
        fun publish(status: Int, line: String?) {
            val script = "window.agentUpdate?.(" + JSONObject.quote(id) + "," + status + "," +
                (line?.let(JSONObject::quote) ?: "null") + ")"
            browser.post {
                if (calls[id] === call) {
                    browser.evaluateJavascript(script, null)
                    if (line == null || status != 200) calls.remove(id)
                }
            }
        }
        call.enqueue(object : Callback {
            override fun onFailure(call: Call, e: IOException) { publish(503, null) }
            override fun onResponse(call: Call, response: Response) {
                response.use {
                    try {
                        if (!response.isSuccessful) return publish(response.code, response.body.string())
                        val source = response.body.source()
                        while (!call.isCanceled()) {
                            val line = source.readUtf8Line() ?: break
                            publish(200, line)
                        }
                    } catch (_: IOException) {
                        return publish(503, null)
                    }
                    publish(200, null)
                }
            }
        })
    }

    @JavascriptInterface
    fun cancel(id: String) { calls.remove(id)?.cancel() }

    fun close() {
        calls.values.forEach { it.cancel() }
        calls.clear()
    }

    override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
        val url = request.url
        if (url.toString() == host.origin + "/") return false
        if (request.hasGesture() && url.scheme in listOf("https", "http") && url.host != host.origin.toUri().host) {
            runCatching { context.startActivity(Intent(Intent.ACTION_VIEW, url)) }
                .onFailure { Toast.makeText(context, "No browser available.", Toast.LENGTH_SHORT).show() }
        }
        return true
    }

    override fun shouldInterceptRequest(view: WebView, request: WebResourceRequest): WebResourceResponse? {
        val uri = request.url
        if (!uri.toString().startsWith(host.origin + "/")) return null
        val path = uri.path.orEmpty()
        val id = path.removePrefix("/native/")
        return try {
            when {
                path.startsWith("/native/") -> stream(requireNotNull(calls[id]), id)
                file.matches(path) -> stream(host.file(path, request.requestHeaders["Range"]), null)
                else -> {
                    val name = if (path == "/") "index.html" else path.removePrefix("/")
                    require(name.matches(Regex("[a-z0-9.]+")))
                    val type = when (name.substringAfterLast('.')) {
                        "html" -> "text/html"
                        "js" -> "text/javascript"
                        "css" -> "text/css"
                        "png" -> "image/png"
                        "svg" -> "image/svg+xml"
                        else -> "application/manifest+json"
                    }
                    WebResourceResponse(type, null, 200, "OK", mapOf(
                        "Content-Security-Policy" to policy,
                        "X-Content-Type-Options" to "nosniff",
                        "Referrer-Policy" to "no-referrer"
                    ), context.assets.open("sessions/$name"))
                }
            }
        } catch (_: Exception) {
            cancel(id)
            WebResourceResponse("text/plain", "UTF-8", 503, "Unavailable", emptyMap(), null)
        }
    }

    private fun stream(call: Call, id: String?): WebResourceResponse {
        val response = call.execute()
        val body = object : FilterInputStream(response.body.byteStream()) {
            override fun close() {
                if (id != null) calls.remove(id)
                response.close()
            }
        }
        val mime = response.header("Content-Type")?.substringBefore(';') ?: "application/octet-stream"
        return WebResourceResponse(mime, null, response.code, response.message.ifEmpty { "Agent" },
            response.headers.toMap().filterKeys { it.lowercase() in setOf("content-range", "accept-ranges", "content-disposition") } + ("Cache-Control" to "no-store"), body)
    }
}

private class Prompts {
    var upload: ValueCallback<Array<Uri>>? = null
    var microphone: PermissionRequest? = null
    var download: String? = null
}

@Composable
internal fun rememberSessions(
    host: Host,
    session: String?,
    opened: () -> Unit,
    onDialog: (Boolean) -> Unit
): WebView {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val preview = remember(host) { mutableStateOf<HtmlPreview?>(null) }
    val transport = remember(host) { Transport(context, host, onDialog) { preview.value = it } }
    preview.value?.let { PreviewDialog(it) { preview.value = null } }
    val prompts = remember(host) { Prompts() }
    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) {
        prompts.upload?.onReceiveValue(it.takeIf { files -> files.isNotEmpty() }?.toTypedArray())
        prompts.upload = null
    }
    val mic = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) prompts.microphone?.grant(arrayOf(PermissionRequest.RESOURCE_AUDIO_CAPTURE))
        else prompts.microphone?.deny()
        prompts.microphone = null
    }
    val save = rememberLauncherForActivityResult(ActivityResultContracts.CreateDocument("application/octet-stream")) { uri ->
        val path = prompts.download
        prompts.download = null
        if (uri != null && path != null) scope.launch {
            runCatching {
                withContext(Dispatchers.IO) {
                    host.file(path).execute().use {
                        check(it.isSuccessful)
                        context.contentResolver.openOutputStream(uri)!!.use(it.body.byteStream()::copyTo)
                    }
                }
            }.onFailure { Toast.makeText(context, "Couldn’t save file.", Toast.LENGTH_SHORT).show() }
        }
    }
    val browser = remember(host) {
        WebView(context).apply {
            settings.javaScriptEnabled = true
            settings.cacheMode = android.webkit.WebSettings.LOAD_NO_CACHE
            settings.allowContentAccess = false
            settings.allowFileAccess = false
            transport.attach(this)
            webChromeClient = object : WebChromeClient() {
                override fun onPermissionRequest(request: PermissionRequest) {
                    if (request.origin.toString().trimEnd('/') != host.origin ||
                        PermissionRequest.RESOURCE_AUDIO_CAPTURE !in request.resources) return request.deny()
                    if (context.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) {
                        request.grant(arrayOf(PermissionRequest.RESOURCE_AUDIO_CAPTURE))
                    } else {
                        prompts.microphone = request
                        mic.launch(Manifest.permission.RECORD_AUDIO)
                    }
                }

                override fun onPermissionRequestCanceled(request: PermissionRequest) { prompts.microphone = null }

                override fun onShowFileChooser(view: WebView, callback: ValueCallback<Array<Uri>>, params: FileChooserParams): Boolean {
                    prompts.upload?.onReceiveValue(null)
                    prompts.upload = callback
                    picker.launch(arrayOf("*/*"))
                    return true
                }
            }
            setDownloadListener { url, _, disposition, mime, _ ->
                if (url.startsWith(host.origin + "/files/")) {
                    prompts.download = Uri.parse(url).encodedPath
                    save.launch(android.webkit.URLUtil.guessFileName(url, disposition, mime))
                }
            }
            loadUrl(host.origin + "/" + (session?.let { "?session=" + Uri.encode(it) } ?: ""))
        }
    }
    LaunchedEffect(session) {
        if (session != null) {
            browser.evaluateJavascript("window.dispatchEvent(new CustomEvent('agent-session',{detail:" + JSONObject.quote(session) + "}))", null)
            opened()
        }
    }
    DisposableEffect(browser) {
        onDispose {
            transport.close()
            browser.destroy()
        }
    }
    return browser
}
