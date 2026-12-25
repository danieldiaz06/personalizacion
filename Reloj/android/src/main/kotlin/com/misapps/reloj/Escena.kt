package com.misapps.reloj

import android.content.Context
import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.Rect
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.Typeface
import java.io.File
import java.text.SimpleDateFormat
import java.util.Calendar
import java.util.Locale
import kotlin.math.max
import kotlin.math.min

/** Ajustes e imágenes. Las imágenes se copian aquí: así siguen aunque se borren de la galería. */
class Ajustes(c: Context) {
    val p = c.getSharedPreferences("reloj", Context.MODE_PRIVATE)!!
    val fondo = File(c.filesDir, "fondo")
    val recorte = File(c.filesDir, "recorte")

    var posicion: Float get() = p.getFloat("posicion", 0.26f); set(v) = p.edit().putFloat("posicion", v).apply()
    /** Alto de las cifras respecto al ancho de la pantalla. */
    var tamano: Float get() = p.getFloat("tamano", 0.30f); set(v) = p.edit().putFloat("tamano", v).apply()
    var grosor: String get() = p.getString("grosor", "normal")!!; set(v) = p.edit().putString("grosor", v).apply()
    var color: String get() = p.getString("color", "auto")!!; set(v) = p.edit().putString("color", v).apply()
    var fecha: Boolean get() = p.getBoolean("fecha", true); set(v) = p.edit().putBoolean("fecha", v).apply()

    /** Avisa al fondo de que ha cambiado una imagen. */
    fun imagenNueva() = p.edit().putLong("imagen", System.currentTimeMillis()).apply()
}

/** Lo que se ve: la imagen, la hora y el sujeto delante de la hora. */
class Escena(private val c: Context, private val a: Ajustes, private val ancho: Int, private val alto: Int) {
    private val detras = abrir(a.fondo)
    private val delante = if (detras != null) abrir(a.recorte) else null
    private val tinta = when (a.color) {
        "blanco" -> Color.WHITE
        "negro" -> Color.rgb(20, 20, 22)
        else -> tono()
    }
    private val pincel = Paint(Paint.ANTI_ALIAS_FLAG or Paint.FILTER_BITMAP_FLAG)

    /** Reducida a lo que cabe en pantalla, para no gastar memoria. */
    private fun abrir(f: File): Bitmap? {
        if (!f.exists()) return null
        val o = BitmapFactory.Options().apply { inJustDecodeBounds = true }
        BitmapFactory.decodeFile(f.path, o)
        if (o.outWidth <= 0) return null
        var n = 1
        while (o.outWidth / (n * 2) >= ancho && o.outHeight / (n * 2) >= alto) n *= 2
        return BitmapFactory.decodeFile(f.path, BitmapFactory.Options().apply { inSampleSize = n })
    }

    /** Llena la pantalla sin deformar la imagen. */
    private fun rellenar(l: Canvas, b: Bitmap) {
        val e = max(ancho / b.width.toFloat(), alto / b.height.toFloat())
        val w = b.width * e
        val h = b.height * e
        l.drawBitmap(b, null, RectF((ancho - w) / 2, (alto - h) / 2, (ancho + w) / 2, (alto + h) / 2), pincel)
    }

    private fun sinImagen(l: Canvas) {
        pincel.shader = LinearGradient(0f, 0f, 0f, alto.toFloat(), Color.rgb(0x26, 0x29, 0x3F), Color.rgb(0x10, 0x11, 0x16), Shader.TileMode.CLAMP)
        l.drawRect(0f, 0f, ancho.toFloat(), alto.toFloat(), pincel)
        pincel.shader = null
    }

    fun dibujar(l: Canvas, cuando: Calendar) {
        if (detras != null) rellenar(l, detras) else sinImagen(l)
        val letra = Paint(Paint.ANTI_ALIAS_FLAG).apply {
            color = tinta
            typeface = c.resources.getFont(when (a.grosor) { "fina" -> R.font.fina; "gruesa" -> R.font.gruesa; else -> R.font.normal })
            textSize = ancho * a.tamano / 0.727f
        }
        val hora = "%d:%02d".format(cuando.get(Calendar.HOUR_OF_DAY), cuando.get(Calendar.MINUTE))
        // Se coloca por la tinta de las cifras, no por la caja del texto.
        val caja = RectF()
        val forma = Path()
        letra.getTextPath(hora, 0, hora.length, 0f, 0f, forma)
        forma.computeBounds(caja, true)
        val cabe = min(1f, ancho * 0.94f / caja.width())
        if (cabe < 1f) {
            letra.textSize *= cabe
            forma.reset()
            letra.getTextPath(hora, 0, hora.length, 0f, 0f, forma)
            forma.computeBounds(caja, true)
        }
        val arriba = min(alto * 0.92f - caja.height(), max(alto * 0.08f, alto * a.posicion - caja.height() / 2))
        forma.offset((ancho - caja.width()) / 2 - caja.left, arriba - caja.top)
        l.drawPath(forma, letra)

        if (a.fecha) {
            val es = Locale.forLanguageTag("es-ES")
            val texto = SimpleDateFormat("EEEE, d 'de' MMMM", es).format(cuando.time).replaceFirstChar { it.uppercase(es) }
            letra.typeface = c.resources.getFont(R.font.normal)
            letra.textSize = max(ancho * 0.045f, caja.height() * 0.15f)
            letra.alpha = 230
            val t = Rect()
            letra.getTextBounds(texto, 0, texto.length, t)
            l.drawText(texto, (ancho - t.width()) / 2f - t.left, arriba - caja.height() * 0.13f - t.bottom, letra)
        }
        if (delante != null) rellenar(l, delante)
    }

    /** El color medio de la franja de la hora, más claro en una imagen oscura y más oscuro en una clara. */
    private fun tono(): Int {
        var r = 0L; var g = 0L; var b = 0L; var n = 0L
        if (detras == null) { r = 0x20; g = 0x23; b = 0x36; n = 1 } else {
            val chica = Bitmap.createScaledBitmap(detras, 48, 96, true)
            for (y in (96 * max(0f, a.posicion - 0.15f)).toInt() until (96 * min(1f, a.posicion + 0.15f)).toInt()) for (x in 8 until 40) {
                val p = chica.getPixel(x, y)
                r += Color.red(p); g += Color.green(p); b += Color.blue(p); n++
            }
        }
        val hsl = aHsl((r / n).toInt(), (g / n).toInt(), (b / n).toInt())
        val s = min(0.75f, hsl[1] * 0.95f)
        val l = if (hsl[2] < 0.55f) min(0.8f, hsl[2] + 0.26f) else max(0.12f, hsl[2] - 0.32f)
        return deHsl(hsl[0], s, l)
    }

    companion object {
        fun aHsl(r: Int, g: Int, b: Int): FloatArray {
            val hsv = FloatArray(3).also { Color.RGBToHSV(r, g, b, it) }
            val l = hsv[2] * (1 - hsv[1] / 2)
            val s = if (l <= 0f || l >= 1f) 0f else (hsv[2] - l) / min(l, 1 - l)
            return floatArrayOf(hsv[0], s, l)
        }

        fun deHsl(h: Float, s: Float, l: Float): Int {
            val v = l + s * min(l, 1 - l)
            return Color.HSVToColor(floatArrayOf(h, if (v <= 0f) 0f else 2 * (1 - l / v), v))
        }
    }
}
