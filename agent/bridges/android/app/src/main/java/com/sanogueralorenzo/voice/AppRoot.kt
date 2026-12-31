package com.sanogueralorenzo.voice

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.rounded.ArrowBack
import androidx.compose.material.icons.rounded.MoreVert
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.sanogueralorenzo.voice.delegation.AgentCard
import com.sanogueralorenzo.voice.delegation.rememberSessions
import com.sanogueralorenzo.voice.settings.SettingsScreen
import com.sanogueralorenzo.voice.overlay.OverlayPositionScreen

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AppRoot(launch: Intent?, consumed: () -> Unit) {
    val nav = rememberNavController()
    val context = LocalContext.current
    val agent = (context.applicationContext as VoiceApp).appGraph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    val permission = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        agent.refreshAlerts()
    }
    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { agent.refreshAlerts() }
    LaunchedEffect(state.address) {
        if (state.address != null && context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            permission.launch(Manifest.permission.POST_NOTIFICATIONS)
        }
    }
    var requested by remember { mutableStateOf<String?>(null) }
    LaunchedEffect(launch, state.open) {
        if (launch == null && state.open == null) return@LaunchedEffect
        nav.popBackStack("sessions", false)
        requested = state.open ?: launch?.getStringExtra("session")
        if (launch?.action == "agent.SETTINGS") nav.navigate("settings")
        consumed()
        agent.opened()
    }
    val browser = state.address?.let { agent.host }?.let { host ->
        rememberSessions(host, requested) { requested = null }
    }
    NavHost(nav, startDestination = "sessions") {
        composable("sessions") {
            Scaffold(modifier = Modifier.imePadding(), topBar = {
                TopAppBar(
                    title = { Text("Sessions") },
                    expandedHeight = 48.dp,
                    actions = {
                        IconButton(onClick = { nav.navigate("settings") { launchSingleTop = true } }) {
                            Icon(Icons.Rounded.MoreVert, "Settings")
                        }
                    }
                )
            }) { padding ->
                Column(Modifier.padding(padding).fillMaxSize()) {
                    if (browser != null) {
                        state.message?.let { Text(it, Modifier.padding(12.dp)) }
                        AndroidView(factory = { browser }, modifier = Modifier.fillMaxSize())
                    } else if (!state.busy || state.message != null) {
                        AgentCard()
                    }
                }
            }
        }
        composable("settings") {
            Scaffold(topBar = {
                TopAppBar(
                    title = { Text("Settings") },
                    navigationIcon = {
                        IconButton(onClick = { nav.popBackStack() }) {
                            Icon(Icons.AutoMirrored.Rounded.ArrowBack, stringResource(R.string.main_back))
                        }
                    }
                )
            }) { padding ->
                SettingsScreen(Modifier.padding(padding)) { nav.navigate("position") }
            }
        }
        composable("position") { OverlayPositionScreen(onBack = nav::popBackStack) }
    }
}
