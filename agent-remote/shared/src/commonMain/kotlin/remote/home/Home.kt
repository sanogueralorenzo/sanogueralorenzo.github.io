package remote.home

import androidx.compose.animation.core.animate
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.AnchoredDraggableState
import androidx.compose.foundation.gestures.DraggableAnchors
import androidx.compose.foundation.gestures.FlingBehavior
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.ScrollScope
import androidx.compose.foundation.gestures.anchoredDraggable
import androidx.compose.foundation.gestures.animateTo
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.HorizontalDivider
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.CompositingStrategy
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.nestedscroll.NestedScrollConnection
import androidx.compose.ui.input.nestedscroll.NestedScrollSource
import androidx.compose.ui.input.nestedscroll.nestedScroll
import androidx.compose.ui.input.pointer.PointerEvent
import androidx.compose.ui.input.pointer.PointerEventType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Velocity
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.time.Clock
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.drop
import kotlinx.coroutines.launch
import remote.*
import remote.composer.Composer

private val SheetMotion = tween<Float>(220)
private val HandleHeight = 48.dp

@Composable
fun Home(remote: Remote) {
    Column(Modifier.fillMaxSize(), horizontalAlignment = Alignment.CenterHorizontally) {
        Row(Modifier.widthIn(max = 640.dp).fillMaxWidth().padding(start = 24.dp, top = 4.dp, end = 12.dp),
            verticalAlignment = Alignment.CenterVertically) {
            if (remote.expanded) Brand(24)
            Spacer(Modifier.weight(1f))
            Action(Symbol.Settings) { remote.settings() }
        }
        ConversationSheet(remote, Modifier.weight(1f).widthIn(max = 640.dp).fillMaxWidth().padding(horizontal = 16.dp))
        Composer(remote)
    }
}

@Composable
private fun ConversationSheet(remote: Remote, modifier: Modifier) {
    val directory = remote.directory
    val scope = rememberCoroutineScope()
    BoxWithConstraints(modifier.clipToBounds()) {
        if (!remote.visible) return@BoxWithConstraints
        if (directory.latest.isEmpty()) {
            if (remote.connected) HomeHare(remote, maxHeight) { 0f }
            return@BoxWithConstraints
        }
        val now by produceState(Clock.System.now().toEpochMilliseconds()) {
            while (true) {
                delay(30000)
                value = Clock.System.now().toEpochMilliseconds()
            }
        }
        val density = LocalDensity.current
        val row = with(density) { maxOf(RecentHeight, 20.sp.toDp() + 16.dp) }
        val space = maxHeight - HandleHeight - row * directory.latest.size
        val travel = with(density) { space.toPx().coerceAtLeast(1f) }
        val sheet = remember(travel) {
            AnchoredDraggableState(remote.expanded, DraggableAnchors { true at 0f; false at travel })
        }
        val threshold = with(density) { minOf(48.dp.toPx(), travel / 2) }
        val gestures = remember(sheet, threshold) { SheetGestures(sheet, travel, threshold, scope) }
        LaunchedEffect(sheet, remote.expanded) {
            if (sheet.settledValue != remote.expanded) sheet.animateTo(remote.expanded, SheetMotion)
        }
        LaunchedEffect(sheet) {
            snapshotFlow { sheet.settledValue }.drop(1).collect { remote.expanded = it }
        }
        Box(Modifier.fillMaxSize()
            .anchoredDraggable(sheet, Orientation.Vertical, flingBehavior = gestures)
            .nestedScroll(gestures)
            .pointerInput(gestures) {
                awaitPointerEventScope {
                    while (true) gestures.onPointerEvent(awaitPointerEvent())
                }
            }) {
            if (remote.connected && space >= 136.dp) {
                HomeHare(remote, space) { sheet.progress(false, true) }
            }
            Column(Modifier.fillMaxSize().graphicsLayer { translationY = sheet.requireOffset() }) {
                SheetHandle(sheet) { scope.launch { sheet.animateTo(!sheet.targetValue, SheetMotion) } }
                Box(Modifier.fillMaxSize()) {
                    History(remote, now, Modifier.panel(sheet, true))
                    Latest(remote, now, Modifier.panel(sheet, false))
                }
            }
        }
    }
}

private class SheetGestures(
    private val sheet: AnchoredDraggableState<Boolean>,
    private val travel: Float,
    private val threshold: Float,
    private val scope: CoroutineScope
) : FlingBehavior, NestedScrollConnection {
    private var canPull = false

    fun onPointerEvent(event: PointerEvent) {
        if (event.type == PointerEventType.Press) canPull = true
        if (event.type != PointerEventType.Scroll) return
        canPull = false
        val change = event.changes.first()
        val open = change.scrollDelta.y > 0f
        if (change.isConsumed || change.scrollDelta.y == 0f || open == sheet.settledValue || sheet.isAnimationRunning) return
        change.consume()
        scope.launch { sheet.animateTo(open, SheetMotion) }
    }

    private fun shouldOpen(velocity: Float): Boolean {
        val projected = sheet.requireOffset() + velocity * .1f
        return if (sheet.settledValue) projected < threshold else projected < travel - threshold
    }

    override fun onPreScroll(available: Offset, source: NestedScrollSource): Offset {
        if (source != NestedScrollSource.UserInput || available.y >= 0f || sheet.requireOffset() == 0f) return Offset.Zero
        return Offset(0f, sheet.dispatchRawDelta(available.y))
    }

    override fun onPostScroll(consumed: Offset, available: Offset, source: NestedScrollSource): Offset {
        if (source != NestedScrollSource.UserInput) return Offset.Zero
        if (consumed.y != 0f) canPull = false
        if (!canPull || available.y <= 0f) return Offset.Zero
        return Offset(0f, sheet.dispatchRawDelta(available.y))
    }

    override suspend fun onPreFling(available: Velocity): Velocity {
        canPull = false
        if (sheet.requireOffset() == 0f) return Velocity.Zero
        sheet.animateTo(shouldOpen(available.y), SheetMotion)
        return Velocity(0f, available.y)
    }

    override suspend fun ScrollScope.performFling(initialVelocity: Float): Float {
        val offset = sheet.requireOffset()
        val target = if (shouldOpen(initialVelocity)) 0f else travel
        if (target == offset) return 0f
        animate(offset, target, animationSpec = SheetMotion) { position, _ ->
            scrollBy(position - sheet.requireOffset())
        }
        return 0f
    }
}

private fun Modifier.panel(sheet: AnchoredDraggableState<Boolean>, expanded: Boolean) = fillMaxSize().graphicsLayer {
    val progress = sheet.progress(false, true)
    compositingStrategy = CompositingStrategy.ModulateAlpha
    alpha = if (expanded) ((progress - .06f) / .12f).coerceIn(0f, 1f)
        else (1f - progress / .06f).coerceAtLeast(0f)
    translationY = if (alpha == 0f) size.height else 0f
}

@Composable
private fun SheetHandle(sheet: AnchoredDraggableState<Boolean>, toggle: () -> Unit) {
    Row(Modifier.fillMaxWidth().height(HandleHeight).clip(CircleShape)
        .semantics { contentDescription = if (sheet.settledValue) "Show latest three" else "Show conversation history" }
        .clickable(role = Role.Button, onClick = toggle)
        .padding(horizontal = 8.dp), verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        HorizontalDivider(Modifier.weight(1f), color = colors.outlineVariant)
        Box(Modifier.size(48.dp, 24.dp).background(colors.surfaceVariant, CircleShape),
            contentAlignment = Alignment.Center) {
            Box(Modifier.graphicsLayer { rotationX = 180f * sheet.progress(false, true) }) {
                Glyph(Symbol.Collapse, colors.onSurfaceVariant, 18)
            }
        }
        HorizontalDivider(Modifier.weight(1f), color = colors.outlineVariant)
    }
}
