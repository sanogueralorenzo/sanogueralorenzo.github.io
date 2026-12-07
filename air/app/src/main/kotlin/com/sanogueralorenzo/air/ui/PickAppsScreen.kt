package com.sanogueralorenzo.air.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.ArrowBack
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.RadioButton
import androidx.compose.material3.Scaffold
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.TopAppBar
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import com.sanogueralorenzo.air.settings.AlertApp
import com.sanogueralorenzo.air.settings.AlertPreferences
import com.sanogueralorenzo.air.settings.EmailApp
import com.sanogueralorenzo.air.settings.isEmailApp

internal enum class AppPicker(val title: String) {
    Calendar("Calendar reminders"),
    Email("Email alerts"),
    Calls("App calls"),
    Notifications("App notifications"),
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable
internal fun PickAppsScreen(
    mode: AppPicker,
    apps: List<AlertApp>,
    preferences: AlertPreferences,
    onBack: () -> Unit,
    onCalendar: (String?) -> Unit,
    onEmailEnabled: (Boolean) -> Unit,
    onEmailApp: (EmailApp) -> Unit,
    onCallApp: (String, Boolean) -> Unit,
    onNotificationApp: (String, Boolean) -> Unit,
) {
    var query by rememberSaveable(mode) { mutableStateOf("") }
    var showAllApps by rememberSaveable(mode) { mutableStateOf(false) }
    val callingAppsOnly = mode == AppPicker.Calls && !showAllApps
    val selected = when (mode) {
        AppPicker.Calendar -> setOfNotNull(preferences.calendarApp)
        AppPicker.Email -> emptySet()
        AppPicker.Calls -> preferences.callApps
        AppPicker.Notifications -> preferences.apps
    }
    val filtered = apps.filter {
        (mode != AppPicker.Notifications || !isEmailApp(it.packageName)) &&
            (!callingAppsOnly || it.likelySupportsCalls || it.packageName in selected) &&
            it.label.contains(query.trim(), ignoreCase = true)
    }
        .sortedByDescending { it.packageName in selected }
    val listModifier = Modifier.fillMaxSize()
        .then(if (mode == AppPicker.Calendar) Modifier.selectableGroup() else Modifier)

    Scaffold(
        topBar = {
            TopAppBar(
                title = { Text(mode.title) },
                navigationIcon = {
                    IconButton(onClick = onBack) {
                        Icon(Icons.AutoMirrored.Outlined.ArrowBack, contentDescription = "Back")
                    }
                },
            )
        },
    ) { insets ->
        LazyColumn(
            modifier = listModifier.padding(insets),
            contentPadding = PaddingValues(bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(2.dp),
        ) {
            if (mode == AppPicker.Email) {
                item {
                    ListItem(
                        headlineContent = { Text("Email alerts") },
                        trailingContent = { Switch(checked = preferences.emailEnabled, onCheckedChange = null) },
                        modifier = Modifier.toggleable(preferences.emailEnabled, role = Role.Switch, onValueChange = onEmailEnabled),
                    )
                }
                item {
                    Column(Modifier.selectableGroup()) {
                        for (app in EmailApp.entries) {
                            AppChoice(app.label, preferences.emailApp == app) { onEmailApp(app) }
                        }
                    }
                }
                return@LazyColumn
            }
            item {
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    label = { Text("Search apps") },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp, vertical = 8.dp),
                )
            }
            if (mode == AppPicker.Calls) {
                item {
                    TextButton(
                        onClick = { showAllApps = !showAllApps },
                        modifier = Modifier.padding(horizontal = 8.dp),
                    ) {
                        Text(if (showAllApps) "Show calling apps" else "Show all apps")
                    }
                }
            }
            if (mode == AppPicker.Calendar && query.isBlank()) {
                item {
                    AppChoice("Off", preferences.calendarApp == null) { onCalendar(null) }
                }
            }
            items(filtered, key = { it.packageName }) { app ->
                val checked = app.packageName in selected
                if (mode == AppPicker.Calendar) {
                    AppChoice(app.label, checked) { onCalendar(app.packageName) }
                } else {
                    val update = if (mode == AppPicker.Calls) onCallApp else onNotificationApp
                    ListItem(
                        headlineContent = { Text(app.label) },
                        trailingContent = { Switch(checked = checked, onCheckedChange = null) },
                        modifier = Modifier.toggleable(checked, role = Role.Switch) { update(app.packageName, it) },
                    )
                }
            }
            if (filtered.isEmpty()) {
                item {
                    Text(
                        if (callingAppsOnly) "No calling apps found." else "No apps found.",
                        style = MaterialTheme.typography.bodyMedium,
                        modifier = Modifier.padding(16.dp),
                    )
                }
            }
        }
    }
}

@Composable
private fun AppChoice(label: String, selected: Boolean, onSelect: () -> Unit) {
    ListItem(
        headlineContent = { Text(label) },
        leadingContent = { RadioButton(selected = selected, onClick = null) },
        modifier = Modifier.selectable(selected, role = Role.RadioButton, onClick = onSelect),
    )
}
