package com.sanogueralorenzo.air.alerts

import android.content.ComponentName
import android.service.notification.NotificationListenerService
import android.service.notification.StatusBarNotification
import com.sanogueralorenzo.air.settings.AlertPermissions
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow

internal class AirNotificationListener : NotificationListenerService() {
    override fun onListenerConnected() {
        instance = this
        mutableConnected.value = true
    }

    override fun onListenerDisconnected() {
        disconnect()
        if (AlertPermissions.read(this).listener) {
            requestRebind(ComponentName(this, AirNotificationListener::class.java))
        }
    }

    override fun onDestroy() {
        disconnect()
        super.onDestroy()
    }

    override fun onNotificationPosted(sbn: StatusBarNotification) {
        WristAlertService.active?.post(sbn)
    }

    override fun onNotificationRemoved(sbn: StatusBarNotification) {
        WristAlertService.active?.remove(sbn.key)
    }

    override fun onNotificationRankingUpdate(rankingMap: RankingMap) {
        WristAlertService.active?.recheckCurrent()
    }

    override fun onInterruptionFilterChanged(interruptionFilter: Int) {
        WristAlertService.active?.recheckCurrent()
    }

    private fun disconnect() {
        if (instance !== this) return
        instance = null
        mutableConnected.value = false
        WristAlertService.active?.discardPending()
    }

    internal companion object {
        @Volatile private var instance: AirNotificationListener? = null
        private val mutableConnected = MutableStateFlow(false)
        val connected = mutableConnected.asStateFlow()

        fun rank(key: String): Ranking? {
            val listener = instance ?: return null
            val ranking = Ranking()
            return ranking.takeIf { listener.currentRanking?.getRanking(key, it) == true }
        }
    }
}
