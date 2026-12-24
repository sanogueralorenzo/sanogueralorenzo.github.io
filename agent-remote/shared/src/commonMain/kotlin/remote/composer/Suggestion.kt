package remote.composer

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import remote.*

@Composable
fun Suggestion(remote: Remote, result: HostReply) {
    Column(Modifier.fillMaxSize().padding(horizontal = 22.dp, vertical = 18.dp),
        horizontalAlignment = Alignment.CenterHorizontally) {
        Column(Modifier.weight(1f).widthIn(max = 540.dp).fillMaxWidth().verticalScroll(rememberScrollState()),
            verticalArrangement = Arrangement.Center) {
            Brand(28)
            Spacer(Modifier.height(20.dp))
            Heading(if (result.choices.isEmpty()) "Right now" else "Which task?")
            Spacer(Modifier.height(20.dp))
            if (result.summary.isNotBlank()) Text(result.summary, lineHeight = 25.sp)
            result.choices.forEach { task ->
                Text(task.title, Modifier.fillMaxWidth().clickable(enabled = remote.canSubmit) { remote.send(choice = task.key) }
                    .padding(vertical = 18.dp), fontSize = 18.sp, lineHeight = 24.sp, maxLines = 3)
                HorizontalDivider(color = colors.outlineVariant)
            }
        }
        Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Action(Symbol.Close) { remote.suggestion = null }
            if (result.choices.isNotEmpty() && !result.inspect) {
                Pill("Start fresh", enabled = remote.canSubmit) { remote.send(choice = "new") }
            }
        }
    }
}
