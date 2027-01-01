package com.sanogueralorenzo.voice

import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.runtime.Composable
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import com.sanogueralorenzo.voice.settings.SettingsScreen
import com.sanogueralorenzo.voice.overlay.OverlayPositionScreen

private const val HOME = "voice_home"
private const val POSITION = "voice_mic_position"

@Composable
fun AppRoot() {
    val navController = rememberNavController()
    Surface(color = MaterialTheme.colorScheme.background) {
        NavHost(navController, startDestination = HOME) {
            composable(HOME) {
                SettingsScreen { navController.navigate(POSITION) { launchSingleTop = true } }
            }
            composable(POSITION) {
                OverlayPositionScreen(onBack = navController::popBackStack)
            }
        }
    }
}
