package com.sanogueralorenzo.air.relay

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent

internal class RelayRecoveryReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action == Intent.ACTION_BOOT_COMPLETED || intent.action == Intent.ACTION_MY_PACKAGE_REPLACED) {
            RelayService.recover(context)
        }
    }
}
