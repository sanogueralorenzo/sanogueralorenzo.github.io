package com.sanogueralorenzo.air.alerts

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

internal class AlertRestartReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action == Intent.ACTION_BOOT_COMPLETED || intent.action == Intent.ACTION_MY_PACKAGE_REPLACED) {
            WristAlertService.recover(context)
        }
    }
}
