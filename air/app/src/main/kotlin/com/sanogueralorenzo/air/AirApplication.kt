package com.sanogueralorenzo.air

import android.app.Application
import android.content.Context
import com.sanogueralorenzo.air.band.FitbitBand
import com.sanogueralorenzo.air.settings.AlertSettings

internal class AirApplication : Application() {
    val settings by lazy { AlertSettings(this) }
    val band by lazy { FitbitBand(this) }
}

internal val Context.air: AirApplication
    get() = applicationContext as AirApplication
