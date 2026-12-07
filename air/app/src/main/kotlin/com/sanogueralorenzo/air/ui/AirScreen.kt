package com.sanogueralorenzo.air.ui

import android.Manifest
import android.bluetooth.BluetoothAdapter
import android.bluetooth.BluetoothDevice
import android.content.ActivityNotFoundException
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.provider.Settings
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.KeyboardArrowRight
import androidx.compose.material.icons.outlined.Apps
import androidx.compose.material.icons.outlined.Bluetooth
import androidx.compose.material.icons.outlined.Call
import androidx.compose.material.icons.outlined.Email
import androidx.compose.material.icons.outlined.Event
import androidx.compose.material.icons.outlined.Notifications
import androidx.compose.material.icons.outlined.StarOutline
import androidx.compose.material3.Button
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.ElevatedCard
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.ListItem
import androidx.compose.material3.ListItemDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import androidx.core.net.toUri
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.LifecycleResumeEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.sanogueralorenzo.air.R
import com.sanogueralorenzo.air.band.BandStatus
import com.sanogueralorenzo.air.band.BuzzResult
import com.sanogueralorenzo.air.band.FitbitBand
import com.sanogueralorenzo.air.relay.AirNotificationListener
import com.sanogueralorenzo.air.relay.RelayService
import com.sanogueralorenzo.air.settings.AlertApp
import com.sanogueralorenzo.air.settings.AlertPermissions
import com.sanogueralorenzo.air.settings.AlertSettings
import com.sanogueralorenzo.air.settings.GOOGLE_CALENDAR
import com.sanogueralorenzo.air.settings.alertApps
import dev.airpulse.fitbit_air.AirLink
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun AirScreen(settings: AlertSettings, band: FitbitBand) {
    val context = LocalContext.current
    val scope = rememberCoroutineScope()
    val preferences by settings.state.collectAsStateWithLifecycle()
    val running by RelayService.running.collectAsStateWithLifecycle()
    val listening by AirNotificationListener.connected.collectAsStateWithLifecycle()
    var permissions by remember { mutableStateOf(AlertPermissions.read(context)) }
    var bandStatus by remember { mutableStateOf(BandStatus.Unknown) }
    var installedApps by remember { mutableStateOf(emptyList<AlertApp>()) }
    var picker by rememberSaveable { mutableStateOf<AppPicker?>(null) }
    var testing by remember { mutableStateOf(false) }
    var testResult by remember { mutableStateOf<BuzzResult?>(null) }

    fun refresh() {
        permissions = AlertPermissions.read(context)
        bandStatus = if (permissions.nearby) band.status() else BandStatus.Unknown
        RelayService.recover(context)
        scope.launch { installedApps = withContext(Dispatchers.IO) { alertApps(context) } }
    }

    val nearby = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { refresh() }
    val favorites = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { refresh() }
    val statusNotification = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { refresh() }

    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) { refresh() }
    LifecycleResumeEffect(band, bandStatus) {
        val connection = if (bandStatus == BandStatus.Paired) band.prepareTestConnection() else null
        onPauseOrDispose { connection?.close() }
    }
    LaunchedEffect(preferences.enabled, running, permissions.ready) {
        if (preferences.enabled && !running && permissions.ready) RelayService.recover(context)
    }
    DisposableEffect(context) {
        val receiver = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) {
                bandStatus = if (permissions.nearby) band.status() else BandStatus.Unknown
                testResult = null
            }
        }
        val filter = IntentFilter(BluetoothAdapter.ACTION_STATE_CHANGED).apply {
            addAction(BluetoothDevice.ACTION_BOND_STATE_CHANGED)
        }
        ContextCompat.registerReceiver(context, receiver, filter, ContextCompat.RECEIVER_EXPORTED)
        onDispose { context.unregisterReceiver(receiver) }
    }

    BackHandler(picker != null) { picker = null }
    val currentPicker = picker
    if (currentPicker != null) {
        PickAppsScreen(
            mode = currentPicker,
            apps = installedApps,
            preferences = preferences,
            onBack = { picker = null },
            onCalendar = { settings.setCalendar(it); picker = null },
            onEmailEnabled = settings::setEmailEnabled,
            onEmailApp = settings::setEmailApp,
            onCallApp = settings::setCallApp,
            onNotificationApp = settings::setApp,
        )
        return
    }

    Scaffold(topBar = { TopAppBar(title = { Text("Air") }) }) { insets ->
        LazyColumn(
            modifier = Modifier.fillMaxSize().padding(insets),
            contentPadding = PaddingValues(start = 16.dp, end = 16.dp, bottom = 20.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            item {
                RelayCard(
                    enabled = preferences.enabled,
                    description = when {
                        !permissions.ready -> "Allow access to get started."
                        preferences.enabled && !listening -> "Waiting for notification access."
                        preferences.enabled && !running -> "Starting wrist alerts…"
                        running && bandStatus == BandStatus.NotPaired -> "Waiting for your band."
                        running && bandStatus == BandStatus.BluetoothOff -> "Bluetooth is off."
                        running -> "On"
                        else -> "Off"
                    },
                    canStart = permissions.ready,
                    onChange = { enabled ->
                        settings.setEnabled(enabled)
                        if (enabled) {
                            RelayService.recover(context)
                            if (!AlertPermissions.granted(context, Manifest.permission.POST_NOTIFICATIONS)) {
                                statusNotification.launch(Manifest.permission.POST_NOTIFICATIONS)
                            }
                        } else {
                            RelayService.stop(context)
                        }
                    },
                )
            }
            if (!permissions.ready) {
                item {
                    AirSection("Setup") {
                        if (!permissions.nearby) {
                            ActionRow("Nearby devices", "Connect to your band", Icons.Outlined.Bluetooth) {
                                nearby.launch(Manifest.permission.BLUETOOTH_CONNECT)
                            }
                        }
                        if (!permissions.listener) {
                            ActionRow("Notification access", "Forward calls and selected alerts", Icons.Outlined.Notifications) {
                                context.startActivity(Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS))
                            }
                        }
                    }
                }
            }
            item {
                BandCard(
                    status = bandStatus,
                    nearby = permissions.nearby,
                    testing = testing,
                    result = testResult,
                    onOpenHealth = { openGoogleHealth(context) },
                    onTest = { pattern ->
                        testResult = null
                        testing = true
                        scope.launch {
                            try {
                                testResult = band.buzz(pattern, reuseTestConnection = true)
                                bandStatus = band.status()
                            } finally {
                                testing = false
                            }
                        }
                    },
                )
            }
            item {
                AirSection("Incoming calls") {
                    ListItem(
                        headlineContent = { Text("Phone calls") },
                        supportingContent = { Text("Default phone app") },
                        leadingContent = { Icon(Icons.Outlined.Call, contentDescription = null) },
                        trailingContent = { Switch(checked = preferences.phoneCalls, onCheckedChange = null) },
                        modifier = Modifier.toggleable(
                            value = preferences.phoneCalls,
                            role = Role.Switch,
                            onValueChange = settings::setPhoneCalls,
                        ),
                        colors = transparentListColors(),
                    )
                    AirDivider()
                    ActionRow(
                        title = "App calls",
                        detail = installedApps.filter { it.packageName in preferences.callApps }
                            .joinToString(", ") { it.label }.ifEmpty { "Choose apps" },
                        icon = Icons.Outlined.Call,
                        onClick = { picker = AppPicker.Calls },
                    )
                }
            }
            item {
                AirSection("Other alerts") {
                    val calendar = installedApps.firstOrNull { it.packageName == preferences.calendarApp }
                    ActionRow(
                        title = "Calendar reminders",
                        detail = calendar?.label ?: when (preferences.calendarApp) {
                            null -> "Off"
                            GOOGLE_CALENDAR -> "Google Calendar · not installed"
                            else -> "Choose an app"
                        },
                        icon = Icons.Outlined.Event,
                        onClick = { picker = AppPicker.Calendar },
                    )
                    AirDivider()
                    val email = preferences.emailApp
                    ActionRow(
                        title = "Email alerts",
                        detail = when {
                            !preferences.emailEnabled -> "Off"
                            installedApps.none { it.packageName == email.packageName } -> "${email.label} · not installed"
                            else -> email.label
                        },
                        icon = Icons.Outlined.Email,
                        onClick = { picker = AppPicker.Email },
                    )
                    AirDivider()
                    val count = installedApps.count { it.packageName in preferences.apps }
                    ActionRow(
                        title = "App notifications",
                        detail = if (count == 0) "Off" else "$count selected",
                        icon = Icons.Outlined.Apps,
                        onClick = { picker = AppPicker.Notifications },
                    )
                }
            }
            item {
                AirSection("Do Not Disturb") {
                    if (!permissions.favorites) {
                        ActionRow(
                            title = "Allow favorite callers",
                            detail = "Allow contacts so Air can check your favorites when Do Not Disturb is on.",
                            icon = Icons.Outlined.StarOutline,
                            onClick = { favorites.launch(Manifest.permission.READ_CONTACTS) },
                        )
                    } else {
                        ListItem(
                            headlineContent = { Text("Favorite callers only") },
                            supportingContent = { Text("Air follows your phone’s Do Not Disturb and silent channels.") },
                            leadingContent = { Icon(Icons.Outlined.StarOutline, contentDescription = null) },
                            colors = transparentListColors(),
                        )
                    }
                }
            }
        }
    }
}

@Composable
private fun RelayCard(enabled: Boolean, description: String, canStart: Boolean, onChange: (Boolean) -> Unit) {
    ElevatedCard(
        colors = CardDefaults.elevatedCardColors(containerColor = MaterialTheme.colorScheme.secondaryContainer),
    ) {
        Row(
            modifier = Modifier.fillMaxWidth()
                .toggleable(enabled, enabled = canStart || enabled, role = Role.Switch, onValueChange = onChange)
                .padding(16.dp),
            horizontalArrangement = Arrangement.spacedBy(14.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            Icon(
                painter = painterResource(R.drawable.ic_air),
                contentDescription = null,
                modifier = Modifier.size(36.dp),
                tint = Color.Unspecified,
            )
            Column(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                Text("Wrist alerts", style = MaterialTheme.typography.titleLarge)
                Text(
                    description,
                    style = MaterialTheme.typography.bodyMedium,
                    modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
                )
            }
            Switch(checked = enabled, onCheckedChange = null, enabled = canStart || enabled)
        }
    }
}

@Composable
private fun BandCard(
    status: BandStatus,
    nearby: Boolean,
    testing: Boolean,
    result: BuzzResult?,
    onOpenHealth: () -> Unit,
    onTest: (AirLink.Pattern) -> Unit,
) {
    AirSection("Fitbit Air") {
        Column(
            Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Text(
                when {
                    testing -> "Sending a test buzz…"
                    result == BuzzResult.Sent -> "Test buzz sent."
                    result == BuzzResult.Busy -> "Band is busy. Try again in a moment."
                    result == BuzzResult.Unavailable -> "Couldn’t reach the band. Keep it nearby and try again."
                    status == BandStatus.BluetoothOff -> "Turn on Bluetooth to reach your band."
                    status == BandStatus.NotPaired -> "Pair your band in Google Health first."
                    status == BandStatus.Paired -> "Paired in Google Health."
                    else -> "Allow Nearby devices to check your band."
                },
                style = MaterialTheme.typography.bodyMedium,
                color = MaterialTheme.colorScheme.onSurfaceVariant,
                modifier = Modifier.semantics { liveRegion = LiveRegionMode.Polite },
            )
            if (status == BandStatus.NotPaired) {
                Button(onClick = onOpenHealth, modifier = Modifier.fillMaxWidth()) {
                    Text("Open Google Health")
                }
            }
            Text("Test buzz", style = MaterialTheme.typography.labelLarge)
            Row(
                modifier = Modifier.fillMaxWidth(),
                horizontalArrangement = Arrangement.spacedBy(8.dp),
                verticalAlignment = Alignment.CenterVertically,
            ) {
                val patterns = listOf(
                    "Phone" to AirLink.Pattern.Call,
                    "Calendar" to AirLink.Pattern.Calendar,
                    "App" to AirLink.Pattern.Alert,
                )
                for ((label, pattern) in patterns) {
                    OutlinedButton(
                        onClick = { onTest(pattern) },
                        enabled = nearby && !testing && status != BandStatus.BluetoothOff,
                        modifier = Modifier.weight(1f).heightIn(min = 48.dp),
                        contentPadding = PaddingValues(horizontal = 6.dp, vertical = 8.dp),
                    ) {
                        Text(label, textAlign = TextAlign.Center)
                    }
                }
            }
        }
    }
}

@Composable
private fun AirSection(title: String, content: @Composable () -> Unit) {
    Surface(
        modifier = Modifier.fillMaxWidth(),
        color = MaterialTheme.colorScheme.surfaceContainerLow,
        shape = MaterialTheme.shapes.large,
    ) {
        Column {
            Text(
                title,
                style = MaterialTheme.typography.titleMedium,
                color = MaterialTheme.colorScheme.primary,
                modifier = Modifier.padding(start = 16.dp, top = 14.dp, end = 16.dp, bottom = 6.dp),
            )
            content()
        }
    }
}

@Composable
private fun ActionRow(title: String, detail: String, icon: ImageVector, onClick: () -> Unit) {
    ListItem(
        headlineContent = { Text(title) },
        supportingContent = { Text(detail) },
        leadingContent = { Icon(icon, contentDescription = null) },
        trailingContent = { Icon(Icons.AutoMirrored.Outlined.KeyboardArrowRight, contentDescription = null) },
        modifier = Modifier.clickable(role = Role.Button, onClick = onClick),
        colors = transparentListColors(),
    )
}

@Composable
private fun transparentListColors() = ListItemDefaults.colors(containerColor = Color.Transparent)

@Composable
private fun AirDivider() {
    Box(Modifier.padding(start = 56.dp, end = 16.dp)) {
        HorizontalDivider(color = MaterialTheme.colorScheme.outlineVariant)
    }
}

private fun openGoogleHealth(context: Context) {
    val packageName = "com.fitbit.FitbitMobile"
    val installed = context.packageManager.getLaunchIntentForPackage(packageName)
    val store = Intent(Intent.ACTION_VIEW, "market://details?id=$packageName".toUri())
    try {
        context.startActivity(installed ?: store)
    } catch (_: ActivityNotFoundException) {
        runCatching {
            val listing = "https://play.google.com/store/apps/details?id=$packageName".toUri()
            context.startActivity(Intent(Intent.ACTION_VIEW, listing))
        }
    }
}
