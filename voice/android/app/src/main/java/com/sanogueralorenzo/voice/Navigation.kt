package com.sanogueralorenzo.voice

import androidx.navigation.NavController

object NavRoutes {
    const val Home = "voice_home"
    const val OverlayPosition = "voice_mic_position"
}

fun NavController.navigateSingleTop(route: String) {
    navigate(route) {
        launchSingleTop = true
    }
}
