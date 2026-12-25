package remote

import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.graphics.painter.Painter

object RemoteIcon : Painter() {
    override val intrinsicSize = Size(256f, 256f)

    override fun DrawScope.onDraw() {
        val background = Brush.linearGradient(listOf(Color(0xFFFF6129), Color(0xFFEB3015)),
            start = Offset(size.width * .2f, 0f), end = Offset(size.width * .75f, size.height))
        drawRoundRect(background, cornerRadius = CornerRadius(size.width * .23f))
        withTransform({
            scale(size.width / 144f, size.height / 144f, Offset.Zero)
            translate(22f, 24f)
        }) {
            hare(Color(0xFFFFF8E3), Color(0xFF281911))
        }
    }
}
