package com.sanogueralorenzo.agentremote

import android.content.ActivityNotFoundException
import android.content.Intent
import android.net.ConnectivityManager
import android.net.Network
import android.net.NetworkCapabilities
import android.net.Uri
import android.os.Handler
import android.os.Looper
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.compose.LifecycleStartEffect
import remote.Remote

private const val Tailscale = "com.tailscale.ipn"
private const val Connect = "$Tailscale.CONNECT_VPN"

private fun ConnectivityManager.hasVpn() =
    getNetworkCapabilities(activeNetwork)?.hasTransport(NetworkCapabilities.TRANSPORT_VPN) == true

@Composable
internal fun WatchTailscale(remote: Remote) {
    if (!remote.usesTailscale) return
    val context = LocalContext.current
    LifecycleStartEffect(remote) {
        val manager = context.getSystemService(ConnectivityManager::class.java)
        var vpn = manager.hasVpn()
        if (!vpn) {
            context.sendBroadcast(Intent(Connect).setClassName(Tailscale, "$Tailscale.IPNReceiver"))
        }
        val callback = object : ConnectivityManager.NetworkCallback() {
            override fun onCapabilitiesChanged(network: Network, capabilities: NetworkCapabilities) {
                val active = capabilities.hasTransport(NetworkCapabilities.TRANSPORT_VPN)
                if (active && !vpn && !remote.pending) remote.refresh()
                vpn = active
            }
        }
        manager.registerDefaultNetworkCallback(callback, Handler(Looper.getMainLooper()))
        onStopOrDispose { manager.unregisterNetworkCallback(callback) }
    }
}

@Composable
internal fun TailscaleAction(remote: Remote) {
    val context = LocalContext.current
    val packages = context.packageManager
    val launch = packages.getLaunchIntentForPackage(Tailscale)
    val connect = Intent(Connect).setPackage(Tailscale)
    val manager = context.getSystemService(ConnectivityManager::class.java)
    val (label, intent) = when {
        !manager.hasVpn() && connect.resolveActivity(packages) != null -> "Connect Tailscale" to connect
        launch != null -> "Open Tailscale" to launch
        else -> "Get Tailscale" to Intent(Intent.ACTION_VIEW, Uri.parse("https://play.google.com/store/apps/details?id=$Tailscale"))
    }
    TextButton(onClick = {
        try {
            context.startActivity(intent)
        } catch (_: ActivityNotFoundException) {
            remote.notice = "Install Tailscale and sign in on this device."
        }
    }) { Text(label) }
}
