package com.sanogueralorenzo.voice.overlay

import com.airbnb.mvrx.MavericksState
import com.airbnb.mvrx.MavericksViewModel
import com.airbnb.mvrx.MavericksViewModelFactory
import com.airbnb.mvrx.ViewModelContext
import com.sanogueralorenzo.voice.VoiceApp
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch

data class OverlayPositionState(
    val positions: OverlayPositions? = null,
    val accessibilityServiceEnabled: Boolean = false
) : MavericksState

class OverlayPositionViewModel(
    initialState: OverlayPositionState,
    private val repository: OverlayRepository
) : MavericksViewModel<OverlayPositionState>(initialState) {
    init {
        repository.positions.setOnEach { copy(positions = it) }
    }

    fun setPositioning(active: Boolean) {
        repository.setPositioning(active)
        if (active) viewModelScope.launch(Dispatchers.IO) {
            val enabled = repository.isAccessibilityServiceEnabled()
            setState { copy(accessibilityServiceEnabled = enabled) }
        }
    }

    fun update(landscape: Boolean, change: (OverlayConfig) -> OverlayConfig) = repository.update(landscape, change)

    companion object : MavericksViewModelFactory<OverlayPositionViewModel, OverlayPositionState> {
        override fun create(viewModelContext: ViewModelContext, state: OverlayPositionState): OverlayPositionViewModel {
            return OverlayPositionViewModel(state, viewModelContext.app<VoiceApp>().appGraph.overlayRepository)
        }
    }
}
