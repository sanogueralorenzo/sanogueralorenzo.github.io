package com.sanogueralorenzo.agentremote

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.compose.LifecycleStartEffect
import kotlinx.coroutines.CompletableDeferred
import remote.AndroidDevice
import remote.App
import remote.Mic
import remote.Remote
import remote.Screen

class MainActivity : ComponentActivity() {
    private lateinit var remote: Remote
    private val alerts = registerForActivityResult(ActivityResultContracts.RequestPermission()) {}
    private var permission = CompletableDeferred<Boolean>()
    private val request = registerForActivityResult(ActivityResultContracts.RequestPermission()) {
        permission.complete(it)
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        val device = AndroidDevice(this) {
            if (checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED) true
            else {
                permission = CompletableDeferred()
                request.launch(Manifest.permission.RECORD_AUDIO)
                permission.await()
            }
        }
        remote = Remote(device, lifecycleScope, ::watchResult)
        val preferences = getSharedPreferences("results", MODE_PRIVATE)
        remote.focus = preferences.getString("focus", null).orEmpty()
        val link = filesDir.resolve("pair")
        remote.start(if (link.exists()) link.readText().also { link.delete() } else "")
        if (savedInstanceState == null && intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY == 0) receive(intent)
        setContent {
            LifecycleStartEffect(remote.key) {
                if (remote.key.isNotEmpty()) {
                    viewResult(remote.key)
                    preferences.edit().putString("focus", remote.key).apply()
                    if (Build.VERSION.SDK_INT >= 33 && !preferences.getBoolean("asked", false) &&
                        checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
                        preferences.edit().putBoolean("asked", true).apply()
                        alerts.launch(Manifest.permission.POST_NOTIFICATIONS)
                    }
                }
                onStopOrDispose {}
            }
            val collapse = remote.screen == Screen.Home && remote.expanded && remote.destination == null
            BackHandler(collapse || remote.destination != null || remote.suggestion != null || remote.mic != Mic.Off ||
                remote.screen == Screen.Turn || remote.screen == Screen.Settings) {
                when {
                    remote.suggestion != null -> remote.suggestion = null
                    remote.mic != Mic.Off -> remote.cancelVoice()
                    collapse -> remote.showProjects(false)
                    else -> remote.home()
                }
            }
            App(remote)
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        receive(intent)
    }

    private fun receive(intent: Intent) {
        if (intent.action == Intent.ACTION_SEND) {
            remote.share { readShare(intent) }
        } else if (intent.data?.host == "result") {
            remote.openResult(intent.data?.lastPathSegment.orEmpty())
        }
    }

    override fun onDestroy() {
        remote.close()
        super.onDestroy()
    }
}
