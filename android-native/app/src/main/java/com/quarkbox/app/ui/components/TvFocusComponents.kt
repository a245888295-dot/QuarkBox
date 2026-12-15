package com.quarkbox.app.ui.components

import android.content.Context
import android.view.inputmethod.InputMethodManager
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.spring
import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.gestures.BringIntoViewSpec
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsFocusedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.Edit
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.composed
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.focus.FocusDirection
import androidx.compose.ui.focus.FocusManager
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.focus.onFocusChanged
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Shape
import androidx.compose.ui.graphics.drawOutline
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.key.Key
import androidx.compose.ui.input.key.KeyEventType
import androidx.compose.ui.input.key.key
import androidx.compose.ui.input.key.onPreviewKeyEvent
import androidx.compose.ui.input.key.type
import androidx.compose.ui.platform.LocalFocusManager
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.zIndex
import com.quarkbox.app.ui.theme.ObsidianColors
import kotlinx.coroutines.delay

/** Warm white-gold focus ring color so focused buttons stand out clearly even on bright Amber surfaces or projectors. */
val TvFocusRingColor = Color(0xFFFFF7DC)
val TvFocusInnerSeamColor = Color(0xE608090C)

fun Modifier.optionalFocusRequester(requester: FocusRequester?): Modifier =
    if (requester != null) this.focusRequester(requester) else this

/**
 * High-contrast TV & D-pad focus highlight:
 *  - Slight spring zoom + zIndex elevation
 *  - Dark inner seam + bright warm-white outer stroke so focus is unmistakable on dark cards AND Amber yellow buttons.
 */
fun Modifier.tvFocusHighlight(
    shape: Shape = RoundedCornerShape(10.dp),
    focusedScale: Float = 1.045f,
    strokeWidth: Dp = 3.dp,
    includeChildren: Boolean = false
): Modifier = composed {
    var focused by remember { mutableStateOf(false) }
    val scale by animateFloatAsState(
        targetValue = if (focused) focusedScale else 1f,
        animationSpec = spring(
            dampingRatio = Spring.DampingRatioMediumBouncy,
            stiffness = Spring.StiffnessMediumLow
        ),
        label = "tvFocusScale"
    )
    this
        .zIndex(if (focused) 2f else 0f)
        .graphicsLayer {
            scaleX = scale
            scaleY = scale
        }
        .onFocusChanged { state ->
            focused = if (includeChildren) state.hasFocus else state.isFocused
        }
        .drawWithContent {
            drawContent()
            if (focused) {
                val outline = shape.createOutline(size, layoutDirection, this)
                val swPx = strokeWidth.toPx()
                // Inner dark contrast seam so bright yellow Amber buttons keep crisp separation from the bright white-gold ring
                drawOutline(
                    outline = outline,
                    color = TvFocusInnerSeamColor,
                    style = Stroke(width = swPx + 2.5.dp.toPx())
                )
                drawOutline(
                    outline = outline,
                    color = TvFocusRingColor,
                    style = Stroke(width = swPx)
                )
            }
        }
}

/**
 * Allows D-pad Up/Down to escape single-line / short TextFields smoothly on TV without trapping the remote cursor.
 */
fun Modifier.tvFieldKeyNav(focusManager: FocusManager): Modifier =
    this.onPreviewKeyEvent { event ->
        if (event.type == KeyEventType.KeyDown) {
            when (event.key) {
                Key.DirectionDown -> focusManager.moveFocus(FocusDirection.Down)
                Key.DirectionUp -> focusManager.moveFocus(FocusDirection.Up)
                else -> false
            }
        } else {
            false
        }
    }

/**
 * TV-friendly text input:
 * - On phones/tablets (`!isTv`), renders a standard OutlinedTextField directly.
 * - On TV / projector (`isTv`), renders a focusable click-to-edit row so D-pad scrolling never auto-pops the IME;
 *   pressing OK/Center opens a dedicated edit dialog and restores row focus when closed.
 */
@Composable
fun TvSafeTextField(
    value: String,
    onValueChange: (String) -> Unit,
    label: String,
    isTv: Boolean,
    modifier: Modifier = Modifier,
    placeholder: String = ""
) {
    val focusManager = LocalFocusManager.current
    val keyboardController = LocalSoftwareKeyboardController.current
    val view = LocalView.current

    fun hideImeOnly() {
        keyboardController?.hide()
        val imm = view.context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
        imm?.hideSoftInputFromWindow(view.windowToken, 0)
    }

    if (!isTv) {
        OutlinedTextField(
            value = value,
            onValueChange = onValueChange,
            singleLine = true,
            keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
            keyboardActions = KeyboardActions(onDone = {
                focusManager.clearFocus()
                hideImeOnly()
            }),
            label = { Text(label) },
            placeholder = if (placeholder.isNotBlank()) ({ Text(placeholder) }) else null,
            colors = OutlinedTextFieldDefaults.colors(
                focusedBorderColor = TvFocusRingColor,
                unfocusedBorderColor = ObsidianColors.Border,
                focusedTextColor = ObsidianColors.TextPrimary,
                unfocusedTextColor = ObsidianColors.TextPrimary
            ),
            modifier = modifier.tvFieldKeyNav(focusManager)
        )
        return
    }

    var isEditing by remember { mutableStateOf(false) }
    var wasEditing by remember { mutableStateOf(false) }
    val rowFocusRequester = remember { FocusRequester() }
    val interaction = remember { MutableInteractionSource() }
    val focused by interaction.collectIsFocusedAsState()

    LaunchedEffect(isEditing) {
        if (wasEditing && !isEditing) {
            delay(80L)
            runCatching { rowFocusRequester.requestFocus() }
        }
        wasEditing = isEditing
    }

    Surface(
        onClick = { isEditing = true },
        interactionSource = interaction,
        shape = RoundedCornerShape(10.dp),
        color = if (focused) ObsidianColors.CardHover else ObsidianColors.Card,
        border = BorderStroke(1.dp, if (focused) TvFocusRingColor else ObsidianColors.Border),
        modifier = modifier
            .focusRequester(rowFocusRequester)
            .tvFocusHighlight(RoundedCornerShape(10.dp), focusedScale = 1.015f)
    ) {
        Row(
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 14.dp, vertical = 12.dp)
        ) {
            Column(modifier = Modifier.weight(1f)) {
                Text(
                    text = label,
                    color = if (focused) ObsidianColors.AmberBright else ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.labelSmall,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Spacer(Modifier.height(2.dp))
                Text(
                    text = value.ifBlank { placeholder.ifBlank { "未设置 · 按确认键输入" } },
                    color = if (value.isNotBlank()) ObsidianColors.TextPrimary else ObsidianColors.TextMuted,
                    style = MaterialTheme.typography.bodyMedium,
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
            }
            Icon(
                imageVector = Icons.Rounded.Edit,
                contentDescription = label,
                tint = if (focused) TvFocusRingColor else ObsidianColors.TextMuted,
                modifier = Modifier.size(18.dp)
            )
        }
    }

    if (isEditing) {
        var draft by remember(value) { mutableStateOf(value) }
        val fieldFocusRequester = remember { FocusRequester() }
        var hideDialogIme by remember { mutableStateOf<(() -> Unit)?>(null) }
        fun finishEditing(confirm: Boolean) {
            hideDialogIme?.invoke()
            if (confirm) onValueChange(draft)
            isEditing = false
        }

        AlertDialog(
            onDismissRequest = { finishEditing(false) },
            containerColor = ObsidianColors.Surface,
            title = { Text(label, color = ObsidianColors.TextPrimary) },
            text = {
                val dialogFocusManager = LocalFocusManager.current
                val dialogKeyboardController = LocalSoftwareKeyboardController.current
                val dialogView = LocalView.current
                DisposableEffect(dialogFocusManager, dialogKeyboardController, dialogView) {
                    hideDialogIme = {
                        dialogKeyboardController?.hide()
                        val imm = dialogView.context.getSystemService(Context.INPUT_METHOD_SERVICE) as? InputMethodManager
                        imm?.hideSoftInputFromWindow(dialogView.windowToken, 0)
                        dialogFocusManager.clearFocus()
                    }
                    onDispose { hideDialogIme = null }
                }
                LaunchedEffect(fieldFocusRequester) {
                    delay(60L)
                    runCatching { fieldFocusRequester.requestFocus() }
                }
                OutlinedTextField(
                    value = draft,
                    onValueChange = { draft = it },
                    singleLine = true,
                    placeholder = if (placeholder.isNotBlank()) ({ Text(placeholder) }) else null,
                    keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done),
                    keyboardActions = KeyboardActions(onDone = { finishEditing(true) }),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = TvFocusRingColor,
                        unfocusedBorderColor = ObsidianColors.Border,
                        focusedTextColor = ObsidianColors.TextPrimary,
                        unfocusedTextColor = ObsidianColors.TextPrimary
                    ),
                    modifier = Modifier
                        .fillMaxWidth()
                        .focusRequester(fieldFocusRequester)
                        .tvFieldKeyNav(dialogFocusManager)
                )
            },
            confirmButton = {
                Button(
                    onClick = { finishEditing(true) },
                    colors = ButtonDefaults.buttonColors(
                        containerColor = ObsidianColors.Amber,
                        contentColor = ObsidianColors.OnAmber
                    ),
                    shape = RoundedCornerShape(10.dp),
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(10.dp))
                ) {
                    Text("确定", fontWeight = FontWeight.Bold)
                }
            },
            dismissButton = {
                TextButton(
                    onClick = { finishEditing(false) },
                    modifier = Modifier.tvFocusHighlight(RoundedCornerShape(8.dp))
                ) {
                    Text("取消", color = ObsidianColors.TextSecondary)
                }
            }
        )
    }
}

/**
 * Keeps focused items in vertical/horizontal TV scroll containers away from screen edges
 * so subtitles, borders, and cards never clip flush against TV/projector bezels.
 */
@OptIn(ExperimentalFoundationApi::class)
object TvSafeMarginBringIntoViewSpec : BringIntoViewSpec {
    override fun calculateScrollDistance(
        offset: Float,
        size: Float,
        containerSize: Float
    ): Float {
        if (containerSize <= 0f) return 0f
        val rawMargin = (containerSize * 0.10f).coerceIn(24f, 108f)
        val margin = minOf(rawMargin, ((containerSize - size) / 2f).coerceAtLeast(0f))
        val trailingEdge = offset + size
        val safeStart = margin
        val safeEnd = containerSize - margin
        return when {
            offset < safeStart && trailingEdge > safeEnd -> 0f
            offset < safeStart -> offset - safeStart
            trailingEdge > safeEnd -> trailingEdge - safeEnd
            else -> 0f
        }
    }
}
