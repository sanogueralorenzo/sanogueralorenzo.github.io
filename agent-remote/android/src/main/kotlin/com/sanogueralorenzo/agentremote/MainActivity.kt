package com.sanogueralorenzo.agentremote

import android.Manifest
import android.content.pm.PackageManager
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.lifecycle.lifecycleScope
import kotlinx.coroutines.CompletableDeferred
import remote.AndroidDevice
import remote.App
import remote.Mic
import remote.Remote
import remote.Screen

class MainActivity : ComponentActivity() {
    private lateinit var remote: Remote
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
        remote = Remote(device, lifecycleScope)
        val link = filesDir.resolve("pair")
        remote.start(if (link.exists()) link.readText().also { link.delete() } else "")
        setContent {
            BackHandler(remote.screen !in listOf(Screen.Sessions, Screen.Pair)) {
                if (remote.mic != Mic.Off) remote.cancelVoice() else remote.navigate(Screen.Sessions)
            }
            App(remote)
        }
    }

    override fun onStart() {
        super.onStart()
        remote.visibility(true)
    }

    override fun onStop() {
        remote.visibility(false)
        if (remote.mic == Mic.On) remote.cancelVoice()
        super.onStop()
    }

    override fun onDestroy() {
        remote.close()
        super.onDestroy()
    }
}
