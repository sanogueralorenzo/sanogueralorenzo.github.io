package com.sanogueralorenzo.air

import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import com.sanogueralorenzo.air.ui.AirScreen
import com.sanogueralorenzo.air.ui.AirTheme

internal class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        setContent {
            AirTheme {
                AirScreen(air.settings, air.band)
            }
        }
    }
}
