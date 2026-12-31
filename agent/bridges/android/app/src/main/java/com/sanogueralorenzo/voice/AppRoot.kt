package com.sanogueralorenzo.voice

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Forum
import androidx.compose.material.icons.rounded.Settings
import androidx.compose.material3.Icon
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.sanogueralorenzo.voice.delegation.AgentCard
import com.sanogueralorenzo.voice.delegation.Sessions
import com.sanogueralorenzo.voice.settings.SettingsScreen
import com.sanogueralorenzo.voice.overlay.OverlayPositionScreen

private enum class Tab(val icon: ImageVector) {
    Sessions(Icons.Rounded.Forum), Settings(Icons.Rounded.Settings)
}

@Composable
fun AppRoot(launch: Intent?, consumed: () -> Unit) {
    val nav = rememberNavController()
    val context = LocalContext.current
    val agent = (context.applicationContext as VoiceApp).appGraph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    var selected by rememberSaveable { mutableStateOf<Tab?>(null) }
    val tab = selected ?: if (state.address != null || state.busy) Tab.Sessions else Tab.Settings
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
    var loaded by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(launch, state.open) {
        if (launch == null && state.open == null) return@LaunchedEffect
        nav.popBackStack("home", false)
        requested = state.open ?: launch?.getStringExtra("session")
        selected = if (launch?.action == "agent.SETTINGS") Tab.Settings else Tab.Sessions
        consumed()
        agent.opened()
    }
    LaunchedEffect(tab, state.address) {
        if (state.address == null) loaded = false else if (tab == Tab.Sessions) loaded = true
    }
    NavHost(nav, startDestination = "home") {
        composable("home") {
            Scaffold(modifier = Modifier.imePadding(), bottomBar = {
                if (!WindowInsets.isImeVisible) NavigationBar {
                    Tab.entries.forEach { item ->
                        NavigationBarItem(selected = item == tab, onClick = { selected = item },
                            icon = { Icon(item.icon, null) }, label = { Text(item.name) })
                    }
                }
            }) { padding ->
                Column(Modifier.padding(padding).fillMaxSize()) {
                    val host = state.address?.let { agent.host }
                    if (tab == Tab.Sessions && host != null) {
                        state.message?.let { Text(it, Modifier.padding(12.dp)) }
                    }
                    if (host != null && (loaded || tab == Tab.Sessions)) {
                        Sessions(host, requested, { requested = null }, visible = tab == Tab.Sessions)
                    }
                    if (tab == Tab.Sessions) {
                        if (host == null && (!state.busy || state.message != null)) AgentCard()
                    } else {
                        SettingsScreen { nav.navigate("position") }
                    }
                }
            }
        }
        composable("position") { OverlayPositionScreen(onBack = nav::popBackStack) }
    }
}
