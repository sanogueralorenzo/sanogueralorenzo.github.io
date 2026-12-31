package com.sanogueralorenzo.voice

import android.content.Intent
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.isImeVisible
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Forum
import androidx.compose.material.icons.rounded.Mic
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
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.sanogueralorenzo.voice.delegation.AgentCard
import com.sanogueralorenzo.voice.delegation.Sessions
import com.sanogueralorenzo.voice.home.VoiceHomeScreen
import com.sanogueralorenzo.voice.overlay.OverlayPositionScreen

private enum class Tab(val icon: ImageVector) {
    Sessions(Icons.Rounded.Forum), Voice(Icons.Rounded.Mic), Settings(Icons.Rounded.Settings)
}

@Composable
fun AppRoot(launch: Intent?, consumed: () -> Unit) {
    val nav = rememberNavController()
    val agent = (LocalContext.current.applicationContext as VoiceApp).appGraph.agentLink
    val state by agent.state.collectAsStateWithLifecycle()
    var tab by rememberSaveable { mutableStateOf(Tab.Voice) }
    var requested by remember { mutableStateOf<String?>(null) }
    var assistant by rememberSaveable { mutableStateOf(false) }
    var loaded by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(launch, state.open) {
        if (launch == null && state.open == null) return@LaunchedEffect
        nav.popBackStack("home", false)
        assistant = launch?.action == Intent.ACTION_ASSIST
        requested = state.open ?: launch?.getStringExtra("session")
        tab = if (assistant || launch?.action == "agent.VOICE") Tab.Voice else Tab.Sessions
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
                        NavigationBarItem(selected = item == tab, onClick = { assistant = false; tab = item },
                            icon = { Icon(item.icon, null) }, label = { Text(item.name) })
                    }
                }
            }) { padding ->
                Column(Modifier.padding(padding).fillMaxSize()) {
                    val host = state.address?.let { agent.host }
                    if (host != null && (loaded || tab == Tab.Sessions)) {
                        Sessions(host, requested, { requested = null }, visible = tab == Tab.Sessions)
                    }
                    if (tab == Tab.Sessions) {
                        if (host == null) AgentCard()
                    } else {
                        VoiceHomeScreen(tab == Tab.Settings, assistant, { assistant = false }) { nav.navigate("position") }
                    }
                }
            }
        }
        composable("position") { OverlayPositionScreen(onBack = nav::popBackStack) }
    }
}
