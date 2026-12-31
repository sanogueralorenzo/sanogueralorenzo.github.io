package com.sanogueralorenzo.voice.home

import com.airbnb.mvrx.MavericksState
import com.airbnb.mvrx.MavericksViewModel
import com.airbnb.mvrx.MavericksViewModelFactory
import com.airbnb.mvrx.ViewModelContext
import com.sanogueralorenzo.voice.VoiceApp
import com.sanogueralorenzo.voice.account.ChatGptAccount
import com.sanogueralorenzo.voice.account.SignInError
import com.sanogueralorenzo.voice.overlay.OverlayRepository
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.TimeoutCancellationException
import kotlinx.coroutines.launch

data class VoiceHomeState(
    val email: String? = null,
    val savedAccounts: List<String> = emptyList(),
    val microphone: Boolean = false,
    val accessibility: Boolean = false,
    val connecting: Boolean = false,
    val message: String? = null
) : MavericksState

class VoiceHomeViewModel(
    initialState: VoiceHomeState,
    private val account: ChatGptAccount,
    private val overlay: OverlayRepository
) : MavericksViewModel<VoiceHomeState>(initialState) {
    private var login: Job? = null

    init {
        account.state.setOnEach { copy(email = it.active, savedAccounts = it.saved) }
        viewModelScope.launch {
            try {
                account.restore()
            } catch (_: Exception) {
                setState { copy(message = "Couldn’t open your saved account.") }
            }
        }
    }

    fun refresh() {
        viewModelScope.launch(Dispatchers.IO) {
            val permission = overlay.hasRecordAudioPermission()
            val service = overlay.isAccessibilityServiceEnabled()
            setState { copy(microphone = permission, accessibility = service) }
        }
    }

    fun signIn(index: Int? = null) {
        if (login?.isActive == true) return
        login = viewModelScope.launch {
            setState { copy(connecting = true, message = null) }
            val result = try {
                account.signIn(index)
                null
            } catch (_: TimeoutCancellationException) {
                "Sign-in timed out. Try again."
            } catch (_: CancellationException) {
                null
            } catch (error: SignInError) {
                error.reason
            } catch (_: Exception) {
                "Couldn’t sign in. Check your connection and try again."
            }
            setState { copy(connecting = false, message = result) }
        }
    }

    fun cancelSignIn() {
        login?.cancel()
    }

    fun signOut() {
        viewModelScope.launch {
            val message = try {
                if (account.signOut()) null else "Signed out locally. Remove Voice in ChatGPT settings to disconnect."
            } catch (_: Exception) {
                "Couldn’t finish signing out. Check ChatGPT settings."
            }
            setState { copy(message = message) }
        }
    }

    companion object : MavericksViewModelFactory<VoiceHomeViewModel, VoiceHomeState> {
        override fun create(viewModelContext: ViewModelContext, state: VoiceHomeState): VoiceHomeViewModel {
            val graph = viewModelContext.app<VoiceApp>().appGraph
            return VoiceHomeViewModel(state, graph.account, graph.overlayRepository)
        }
    }
}
