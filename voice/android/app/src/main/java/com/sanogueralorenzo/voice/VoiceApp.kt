package com.sanogueralorenzo.voice

import android.app.Application
import android.os.StrictMode
import com.airbnb.mvrx.Mavericks
import com.sanogueralorenzo.voice.di.AppGraph
import dev.zacsweers.metro.createGraphFactory

class VoiceApp : Application() {
    val appGraph: AppGraph by lazy {
        createGraphFactory<AppGraph.Factory>().create(this)
    }

    override fun onCreate() {
        super.onCreate()
        if (BuildConfig.DEBUG) {
            StrictMode.setThreadPolicy(StrictMode.ThreadPolicy.Builder().detectAll().penaltyLog().build())
            StrictMode.setVmPolicy(StrictMode.VmPolicy.Builder().detectAll().penaltyLog().build())
        }
        Mavericks.initialize(this)
    }
}
