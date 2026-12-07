package com.sanogueralorenzo.air.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.automirrored.outlined.ArrowBack
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.ListItem
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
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
import com.sanogueralorenzo.air.settings.missingCalendarLabel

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
    onEmailEnabled: (Boolean) -> Unit,
    onAppChanged: (String, Boolean) -> Unit,
) {
    var query by rememberSaveable(mode) { mutableStateOf("") }
    var showAllApps by rememberSaveable(mode) { mutableStateOf(false) }
    val selected = when (mode) {
        AppPicker.Calendar -> preferences.calendarApps
        AppPicker.Email -> preferences.emailApps
        AppPicker.Calls -> preferences.callApps
        AppPicker.Notifications -> preferences.apps
    }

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
            modifier = Modifier.fillMaxSize().padding(insets),
            contentPadding = PaddingValues(bottom = 16.dp),
            verticalArrangement = Arrangement.spacedBy(2.dp),
        ) {
            if (mode == AppPicker.Email) {
                item {
                    AppToggle("Email alerts", preferences.emailEnabled, onEmailEnabled)
                }
                items(EmailApp.entries, key = { it.packageName }) { app ->
                    AppToggle(app.label, app.packageName in selected) {
                        onAppChanged(app.packageName, it)
                    }
                }
                return@LazyColumn
            }
            val callingAppsOnly = mode == AppPicker.Calls && !showAllApps
            val available = if (mode == AppPicker.Calendar) {
                apps + selected.filter { name -> apps.none { it.packageName == name } }
                    .map { AlertApp(it, missingCalendarLabel(it), likelySupportsCalls = false) }
            } else {
                apps
            }
            val filtered = available.filter {
                (mode != AppPicker.Notifications || !isEmailApp(it.packageName)) &&
                    (!callingAppsOnly || it.likelySupportsCalls || it.packageName in selected) &&
                    it.label.contains(query.trim(), ignoreCase = true)
            }.sortedByDescending { it.packageName in selected }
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
            items(filtered, key = { it.packageName }) { app ->
                AppToggle(app.label, app.packageName in selected) {
                    onAppChanged(app.packageName, it)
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
private fun AppToggle(label: String, selected: Boolean, onChange: (Boolean) -> Unit) {
    ListItem(
        headlineContent = { Text(label) },
        trailingContent = { Switch(checked = selected, onCheckedChange = null) },
        modifier = Modifier.toggleable(selected, role = Role.Switch, onValueChange = onChange),
    )
}
