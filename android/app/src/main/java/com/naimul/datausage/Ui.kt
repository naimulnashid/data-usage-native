package com.naimul.datausage

import android.app.AlertDialog
import android.content.Context
import android.content.res.ColorStateList
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.ColorDrawable
import android.graphics.drawable.Drawable
import android.graphics.drawable.GradientDrawable
import android.graphics.drawable.InsetDrawable
import android.graphics.drawable.RippleDrawable
import android.graphics.drawable.StateListDrawable
import android.text.InputType
import android.text.method.HideReturnsTransformationMethod
import android.text.method.PasswordTransformationMethod
import android.text.TextUtils
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.EditText
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.Switch
import android.widget.TextView

/** One theme's colours. */
class Colors(
    val bg: Int, val card: Int, val cardBorder: Int, val input: Int, val inputBorder: Int,
    val text: Int, val textDim: Int, val textFaint: Int,
    val accent: Int, val accentBright: Int, val onAccent: Int, val accentDim: Int,
    val warn: Int, val bad: Int, val badDim: Int,
    val ripple: Int, val scrim: Int, val switchThumb: Int, val switchTrack: Int,
)

/**
 * The app's look, in code.
 *
 * The same reason as everything else here: no dependencies, so no Material
 * Components and no AppCompat -- only framework views and drawables, styled to
 * match the dashboard. Dark is true black, cards lifted by a faint border
 * rather than a shadow (a black shadow on black does nothing), in Android
 * Green. Light is Onyx's: white cards on grey, and a deeper green, because the
 * bright one cannot be read on white.
 *
 * A view takes its colours when it is made, so changing `light` shows only
 * once the screen is rebuilt: MainActivity.flipTheme does both.
 */
object Palette {
    private val DARK = Colors(
        bg = 0xFF000000.toInt(),
        card = 0xFF0E0F11.toInt(),
        cardBorder = 0xFF1F2125.toInt(),
        input = 0xFF16181B.toInt(),
        inputBorder = 0xFF2A2D33.toInt(),
        text = 0xFFF2F2F5.toInt(),
        textDim = 0xFFA9A9B4.toInt(),
        // 4.6:1 on black, the floor for small text.
        textFaint = 0xFF7C7C88.toInt(),
        accent = 0xFF3DDC84.toInt(),
        accentBright = 0xFF66EDA5.toInt(),
        // Near-black, 10.57:1. White on this green would be 1.78:1.
        onAccent = 0xFF06140C.toInt(),
        accentDim = 0x223DDC84,
        warn = 0xFFF5B83D.toInt(),
        bad = 0xFFFF6B6B.toInt(),
        badDim = 0x22FF6B6B,
        ripple = 0x22FFFFFF,
        scrim = 0xF2000000.toInt(),
        switchThumb = 0xFFBDBDC6.toInt(),
        switchTrack = 0xFFFFFFFF.toInt(),
    )

    private val LIGHT = Colors(
        bg = 0xFFE6E6EA.toInt(),
        card = 0xFFFFFFFF.toInt(),
        cardBorder = 0xFFE3E5EA.toInt(),
        input = 0xFFEEF0F3.toInt(),
        inputBorder = 0xFFCFD2D9.toInt(),
        text = 0xFF16171A.toInt(),
        textDim = 0xFF52525B.toInt(),
        textFaint = 0xFF64646E.toInt(),
        accent = 0xFF007A3D.toInt(),
        accentBright = 0xFF006633.toInt(),
        onAccent = 0xFFFFFFFF.toInt(),
        accentDim = 0x1A007A3D,
        warn = 0xFF9A5B00.toInt(),
        bad = 0xFFB42318.toInt(),
        badDim = 0x1AD92D20,
        ripple = 0x1A16171A,
        scrim = 0xF2E6E6EA.toInt(),
        switchThumb = 0xFF80808B.toInt(),
        switchTrack = 0xFF16171A.toInt(),
    )

    var light = false
    private val now get() = if (light) LIGHT else DARK

    val BG get() = now.bg
    val CARD get() = now.card
    val CARD_BORDER get() = now.cardBorder
    val INPUT get() = now.input
    val INPUT_BORDER get() = now.inputBorder
    val TEXT get() = now.text
    val TEXT_DIM get() = now.textDim
    val TEXT_FAINT get() = now.textFaint
    val ACCENT get() = now.accent
    val ACCENT_BRIGHT get() = now.accentBright
    /** Text on the accent. */
    val ON_ACCENT get() = now.onAccent
    val ACCENT_DIM get() = now.accentDim
    val WARN get() = now.warn
    /** Red is for genuine problems only, as on the dashboard. */
    val BAD get() = now.bad
    val BAD_DIM get() = now.badDim
    val RIPPLE get() = now.ripple
    /** Behind the status bar, which content scrolls under. */
    val SCRIM get() = now.scrim
    val SWITCH_THUMB get() = now.switchThumb
    val SWITCH_TRACK get() = now.switchTrack
}

/** Figures of one width, so a count does not shift as it changes. */
private const val TABULAR = "tnum"

class Ui(private val context: Context) {

    fun dp(v: Int): Int = (v * context.resources.displayMetrics.density).toInt()
    private fun dpf(v: Int): Float = v * context.resources.displayMetrics.density

    /*
      Geist (SIL Open Font License: android/GEIST-OFL.txt), cut to Western letters:
      whole, it would triple the app. A file per weight, not the variable font,
      whose weight Android 8 ignores.
     */
    private val regular: Typeface = context.resources.getFont(R.font.geist_regular)
    private val medium: Typeface = context.resources.getFont(R.font.geist_medium)

    fun rounded(fill: Int, radius: Int, stroke: Int = 0, strokeColor: Int = Color.TRANSPARENT) =
        GradientDrawable().apply {
            setColor(fill)
            cornerRadius = dpf(radius)
            if (stroke > 0) setStroke(dp(stroke), strokeColor)
        }

    private fun pressable(base: Drawable, radius: Int, ripple: Int): Drawable =
        RippleDrawable(ColorStateList.valueOf(ripple), base, rounded(Color.WHITE, radius))

    fun column(): LinearLayout = LinearLayout(context).apply { orientation = LinearLayout.VERTICAL }

    fun row(): LinearLayout = LinearLayout(context).apply {
        orientation = LinearLayout.HORIZONTAL
        gravity = Gravity.CENTER_VERTICAL
    }

    fun gap(height: Int): View = View(context).apply {
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, dp(height))
    }

    fun divider(): View = View(context).apply {
        background = ColorDrawable(Palette.CARD_BORDER)
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, dp(1)).apply {
            topMargin = dp(16)
            bottomMargin = dp(16)
        }
    }

    /* ------------------------------------------------------------ text */

    fun text(
        value: String = "",
        size: Float = 14f,
        color: Int = Palette.TEXT_DIM,
        bold: Boolean = false,
    ) = TextView(context).apply {
        text = value
        setTextSize(TypedValue.COMPLEX_UNIT_SP, size)
        setTextColor(color)
        typeface = if (bold) medium else regular
        fontFeatureSettings = TABULAR
        setLineSpacing(0f, 1.2f)
    }

    /**
     * The framework gives a dialog's title and buttons a font of their own, which
     * no theme attribute reaches. The message is its only regular text.
     */
    fun dress(dialog: AlertDialog) {
        fun walk(view: View) {
            if (view is TextView) view.typeface = if (view.id == android.R.id.message) regular else medium
            if (view is ViewGroup) for (i in 0 until view.childCount) walk(view.getChildAt(i))
        }
        dialog.window?.decorView?.let(::walk)
    }

    /** Small caps-style section label above a group of controls. */
    fun overline(value: String) = text(value.uppercase(), 11f, Palette.TEXT_FAINT, bold = true).apply {
        letterSpacing = 0.08f
    }

    /* ----------------------------------------------------------- cards */

    /**
     * A card: a titled panel with its own body column, returned so callers
     * add their controls to it. `subtitle` is a TextView so it can change.
     */
    class Card(val view: LinearLayout, val body: LinearLayout, val subtitle: TextView)

    fun card(title: String, subtitle: String = ""): Card {
        val outer = column().apply {
            background = rounded(Palette.CARD, 18, 1, Palette.CARD_BORDER)
            setPadding(dp(18), dp(18), dp(18), dp(18))
            layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply {
                topMargin = dp(14)
            }
        }
        outer.addView(text(title, 17f, Palette.TEXT, bold = true))
        val sub = text(subtitle, 13.5f, Palette.TEXT_DIM).apply {
            setPadding(0, dp(4), 0, 0)
            visibility = if (subtitle.isEmpty()) View.GONE else View.VISIBLE
        }
        outer.addView(sub)
        val body = column().apply { setPadding(0, dp(14), 0, 0) }
        outer.addView(body)
        return Card(outer, body, sub)
    }

    /* --------------------------------------------------------- buttons */

    enum class Kind { PRIMARY, SECONDARY, QUIET, DANGER }

    fun button(label: String, kind: Kind = Kind.SECONDARY, onClick: () -> Unit) = TextView(context).apply {
        text = label
        gravity = Gravity.CENTER
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
        typeface = medium
        isClickable = true
        isFocusable = true
        minHeight = dp(48)
        setPadding(dp(18), dp(12), dp(18), dp(12))
        when (kind) {
            Kind.PRIMARY -> {
                setTextColor(Palette.ON_ACCENT)
                background = pressable(rounded(Palette.ACCENT, 14), 14, 0x33000000)
            }
            Kind.SECONDARY -> {
                setTextColor(Palette.TEXT)
                background = pressable(rounded(Palette.INPUT, 14, 1, Palette.INPUT_BORDER), 14, Palette.RIPPLE)
            }
            Kind.QUIET -> {
                setTextColor(Palette.ACCENT)
                background = pressable(rounded(Color.TRANSPARENT, 14), 14, Palette.ACCENT_DIM)
            }
            Kind.DANGER -> {
                setTextColor(Palette.BAD)
                background = pressable(rounded(Color.TRANSPARENT, 14), 14, Palette.BAD_DIM)
            }
        }
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply { topMargin = dp(10) }
        setOnClickListener { onClick() }
    }

    /** Dims a button that would do nothing just now, and stops it answering. */
    fun enable(button: View, on: Boolean) {
        button.isEnabled = on
        button.alpha = if (on) 1f else 0.6f
    }

    /** A small button that sits at the end of a row. */
    fun smallButton(label: String, onClick: () -> Unit) = TextView(context).apply {
        text = label
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 13.5f)
        typeface = medium
        setTextColor(Palette.ON_ACCENT)
        gravity = Gravity.CENTER
        setPadding(dp(14), dp(8), dp(14), dp(8))
        background = pressable(rounded(Palette.ACCENT, 999), 999, 0x33000000)
        isClickable = true
        setOnClickListener { onClick() }
    }

    /**
     * A bordered icon button for the end of the header. It draws at 40dp,
     * flush with the cards' right edge, inside a 48dp touch target.
     */
    fun iconButton(icon: Int, label: String, onClick: () -> Unit) = ImageView(context).apply {
        setImageResource(icon)
        imageTintList = ColorStateList.valueOf(Palette.TEXT_DIM)
        contentDescription = label
        tooltipText = label
        background = InsetDrawable(
            pressable(rounded(Palette.CARD, 12, 1, Palette.INPUT_BORDER), 12, Palette.RIPPLE),
            dp(8), dp(4), 0, dp(4),
        )
        setPadding(dp(18), dp(14), dp(10), dp(14))
        layoutParams = LinearLayout.LayoutParams(dp(48), dp(48))
        isClickable = true
        isFocusable = true
        setOnClickListener { onClick() }
    }

    /** A pill label: "On", "Needs attention". */
    fun badge(value: String, fg: Int, bg: Int) = text(value, 12f, fg, bold = true).apply {
        background = rounded(bg, 999)
        setPadding(dp(10), dp(3), dp(10), dp(3))
    }

    /* ----------------------------------------------------------- notes */

    enum class Tone { GOOD, BAD, BUSY }

    /**
     * What the last action in a card came to, said in the card and left there
     * until the next one. A toast is gone in seconds and Android 12 and later
     * cut it at two lines, which lost most of a connection error.
     */
    class Note(val view: TextView, private val ui: Ui) {
        /** What it says now, so a rebuilt screen can say it again. */
        var said: Pair<Tone, String>? = null
            private set

        fun say(tone: Tone, message: String) {
            said = tone to message
            view.text = message
            view.setTextColor(
                when (tone) {
                    Tone.GOOD -> Palette.ACCENT_BRIGHT
                    Tone.BAD -> Palette.BAD
                    Tone.BUSY -> Palette.TEXT_DIM
                },
            )
            view.background = ui.rounded(
                when (tone) {
                    Tone.GOOD -> Palette.ACCENT_DIM
                    Tone.BAD -> Palette.BAD_DIM
                    Tone.BUSY -> Palette.INPUT
                },
                12,
            )
            view.visibility = View.VISIBLE
        }

        fun clear() {
            said = null
            view.visibility = View.GONE
        }
    }

    fun note(): Note = Note(
        text("", 13.5f).apply {
            setPadding(dp(14), dp(11), dp(14), dp(11))
            setTextIsSelectable(true)
            accessibilityLiveRegion = View.ACCESSIBILITY_LIVE_REGION_POLITE
            visibility = View.GONE
            layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply { topMargin = dp(12) }
        },
        this,
    )

    /* ---------------------------------------------------------- inputs */

    fun field(hintText: String, inputKind: Int) = EditText(context).apply {
        hint = hintText
        inputType = inputKind
        setSingleLine()
        typeface = regular
        setTextColor(Palette.TEXT)
        setHintTextColor(Palette.TEXT_FAINT)
        setTextSize(TypedValue.COMPLEX_UNIT_SP, 15f)
        setPadding(dp(14), dp(12), dp(14), dp(12))
        background = StateListDrawable().apply {
            addState(intArrayOf(android.R.attr.state_focused), rounded(Palette.INPUT, 12, 2, Palette.ACCENT))
            addState(intArrayOf(), rounded(Palette.INPUT, 12, 1, Palette.INPUT_BORDER))
        }
        layoutParams = LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT)
    }

    fun fieldLabel(value: String) = text(value, 13f, Palette.TEXT_DIM, bold = true).apply {
        setPadding(0, dp(14), 0, dp(6))
    }

    /**
     * A password field with a Show / Hide toggle inside its right edge.
     *
     * Masked by its transformation method, set AFTER `field()` has made it
     * single-line: `setSingleLine()` installs its own transformation, which
     * silently replaced the password one -- every build before 1.5 showed the
     * token in clear. The input type stays a password type throughout, so the
     * keyboard never learns the token.
     */
    fun secretField(hintText: String): Pair<View, EditText> {
        val edit = field(hintText, InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD).apply {
            setPadding(dp(14), dp(12), dp(64), dp(12))
            transformationMethod = PasswordTransformationMethod.getInstance()
            // A password input type switches the field to monospace; the
            // hint must read in the normal face.
            typeface = regular
        }
        val toggle = text("Show", 13f, Palette.ACCENT, bold = true).apply {
            setPadding(dp(14), dp(12), dp(14), dp(12))
            isClickable = true
            setOnClickListener {
                val reveal = edit.transformationMethod is PasswordTransformationMethod
                val at = edit.selectionEnd
                edit.transformationMethod =
                    if (reveal) HideReturnsTransformationMethod.getInstance()
                    else PasswordTransformationMethod.getInstance()
                edit.setSelection(at.coerceAtMost(edit.text.length))
                text = if (reveal) "Hide" else "Show"
            }
        }
        val frame = android.widget.FrameLayout(context).apply {
            addView(edit)
            addView(
                toggle,
                android.widget.FrameLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT, Gravity.END or Gravity.CENTER_VERTICAL),
            )
        }
        return frame to edit
    }

    fun switch(checked: Boolean) = Switch(context).apply {
        isChecked = checked
        val states = arrayOf(intArrayOf(android.R.attr.state_checked), intArrayOf())
        thumbTintList = ColorStateList(states, intArrayOf(Palette.ACCENT, Palette.SWITCH_THUMB))
        // The framework draws the track at ~30% of this, so the off colour is
        // much stronger than it looks here, or the switch vanishes on the card.
        trackTintList = ColorStateList(states, intArrayOf(Palette.ACCENT, Palette.SWITCH_TRACK))
    }

    /* ------------------------------------------------------ list rows */

    /**
     * A status row: a coloured dot, a title, a line under it, and optionally a
     * control at the end. Used for the permission checklist.
     */
    fun statusRow(dotColor: Int, title: String, detail: String, end: View? = null): LinearLayout {
        val row = row().apply { setPadding(0, dp(8), 0, dp(8)) }
        row.addView(dot(dotColor), LinearLayout.LayoutParams(dp(10), dp(10)).apply { rightMargin = dp(14) })
        val texts = column().apply {
            addView(text(title, 15f, Palette.TEXT, bold = true))
            if (detail.isNotEmpty()) {
                addView(text(detail, 13f, Palette.TEXT_DIM).apply { setPadding(0, dp(2), 0, 0) })
            }
        }
        row.addView(texts, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
        if (end != null) {
            row.addView(end, LinearLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT).apply { leftMargin = dp(12) })
        }
        return row
    }

    fun dot(color: Int) = View(context).apply {
        background = GradientDrawable().apply {
            shape = GradientDrawable.OVAL
            setColor(color)
        }
    }

    /** One label/value pair in the status card's grid. */
    fun stat(label: String): Pair<View, TextView> {
        val value = text("", 15f, Palette.TEXT, bold = true).apply {
            maxLines = 2
            ellipsize = TextUtils.TruncateAt.END
        }
        val box = column().apply {
            addView(overline(label))
            addView(value.apply { setPadding(0, dp(4), 0, 0) })
        }
        return box to value
    }
}
