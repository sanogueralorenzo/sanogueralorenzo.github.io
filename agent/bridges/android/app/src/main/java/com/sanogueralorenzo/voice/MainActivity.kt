package com.sanogueralorenzo.voice

import android.os.Bundle
import android.content.Intent
import androidx.compose.runtime.mutableStateOf
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import com.sanogueralorenzo.voice.ui.theme.VoiceTheme

class MainActivity : ComponentActivity() {
    private val launch = mutableStateOf<Intent?>(null)

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        accept(intent)
    }

    private fun accept(intent: Intent) {
        if (intent.action in listOf("agent.SETTINGS", "agent.SESSION")) launch.value = intent
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        if (savedInstanceState == null) accept(intent)
        enableEdgeToEdge()
        setContent {
            VoiceTheme {
                AppRoot(launch.value) { launch.value = null }
            }
        }
    }
}
