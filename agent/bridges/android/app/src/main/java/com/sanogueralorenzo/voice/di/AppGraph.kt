package com.sanogueralorenzo.voice.di

import android.app.Application
import android.content.Context
import com.sanogueralorenzo.voice.account.ChatGptAccount
import com.sanogueralorenzo.voice.dictation.Transcripts
import com.sanogueralorenzo.voice.dictation.VoiceApi
import com.sanogueralorenzo.voice.delegation.AgentLink
import com.sanogueralorenzo.voice.overlay.OverlayRepository
import dev.zacsweers.metro.AppScope
import dev.zacsweers.metro.DependencyGraph
import dev.zacsweers.metro.Provides
import dev.zacsweers.metro.SingleIn

@SingleIn(AppScope::class)
@DependencyGraph(AppScope::class)
interface AppGraph {
    val agentLink: AgentLink
    val account: ChatGptAccount
    val voiceApi: VoiceApi
    val history: Transcripts
    val overlayRepository: OverlayRepository

    @Provides
    fun provideApplicationContext(application: Application): Context = application

    @DependencyGraph.Factory
    fun interface Factory {
        fun create(@Provides application: Application): AppGraph
    }
}
