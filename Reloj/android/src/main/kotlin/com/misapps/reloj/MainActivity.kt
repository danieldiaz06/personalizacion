package com.misapps.reloj

import android.app.Activity
import android.app.WallpaperManager
import android.content.ActivityNotFoundException
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.Typeface
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Bundle
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.widget.LinearLayout
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import java.io.File
import java.util.Calendar

class MainActivity : Activity() {
    private lateinit var ajustes: Ajustes
    private lateinit var muestra: Muestra
    private lateinit var columna: LinearLayout

    private fun dp(n: Int) = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, n.toFloat(), resources.displayMetrics).toInt()

    private fun boton(texto: String, marcado: Boolean, alPulsar: () -> Unit) = TextView(this).apply {
        text = texto
        textSize = 15f
        gravity = Gravity.CENTER
        minHeight = dp(48)
        setPadding(dp(10), dp(8), dp(10), dp(8))
        setTextColor(if (marcado) Color.rgb(0x12, 0x13, 0x15) else Color.WHITE)
        if (marcado) typeface = Typeface.DEFAULT_BOLD
        isSelected = marcado
        background = GradientDrawable().apply {
            cornerRadius = dp(14).toFloat()
            setColor(if (marcado) Color.WHITE else Color.rgb(0x2C, 0x2E, 0x34))
        }
        isFocusable = true
        setOnClickListener { alPulsar() }
    }

    private fun fila(titulo: String, vararg botones: View) {
        columna.addView(TextView(this).apply {
            text = titulo
            textSize = 14f
            typeface = Typeface.DEFAULT_BOLD
            setTextColor(Color.rgb(0xB0, 0xB4, 0xBA))
            setPadding(0, dp(18), 0, dp(6))
        })
        columna.addView(LinearLayout(this).apply {
            botones.forEachIndexed { i, b ->
                addView(b, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { if (i > 0) leftMargin = dp(8) })
            }
        })
    }

    private fun <T> opciones(titulo: String, actual: T, vararg lista: Pair<String, T>, cambiar: (T) -> Unit) =
        fila(titulo, *lista.map { (n, v) -> boton(n, v == actual) { cambiar(v); componer() } }.toTypedArray())

    /** Se vuelve a montar con cada cambio: son cuatro botones. */
    private fun componer() {
        columna.removeAllViews()
        (muestra.parent as? LinearLayout)?.removeView(muestra)
        val m = resources.displayMetrics
        val alto = dp(320)
        columna.addView(muestra, LinearLayout.LayoutParams(alto * m.widthPixels / m.heightPixels, alto).apply { gravity = Gravity.CENTER_HORIZONTAL })
        muestra.renovar()

        fila("Imagen", boton("Elegir imagen", false) { elegir(FONDO, "image/*") })
        val hay = ajustes.recorte.exists()
        fila(
            "Delante de la hora",
            boton(if (hay) "Cambiar recorte" else "Elegir recorte (PNG)", false) {
                if (ajustes.fondo.exists()) elegir(RECORTE, "image/png") else avisar("Elige antes la imagen de fondo.")
            },
            boton("Nada", !hay) { ajustes.recorte.delete(); ajustes.imagenNueva(); componer() },
        )
        opciones("Posición", ajustes.posicion, "Arriba" to 0.18f, "Media" to 0.26f, "Centro" to 0.5f, "Abajo" to 0.72f) { ajustes.posicion = it }
        opciones("Tamaño", ajustes.tamano, "Mediano" to 0.22f, "Grande" to 0.30f, "Enorme" to 0.36f) { ajustes.tamano = it }
        opciones("Grosor", ajustes.grosor, "Fina" to "fina", "Normal" to "normal", "Gruesa" to "gruesa") { ajustes.grosor = it }
        opciones("Color", ajustes.color, "A juego" to "auto", "Blanco" to "blanco", "Negro" to "negro") { ajustes.color = it }
        opciones("Fecha encima", ajustes.fecha, "Sí" to true, "No" to false) { ajustes.fecha = it }
        columna.addView(TextView(this).apply {
            text = "El recorte es la misma imagen con el fondo transparente. En la galería de muchos móviles se saca manteniendo pulsado el sujeto."
            textSize = 14f
            setTextColor(Color.rgb(0xB0, 0xB4, 0xBA))
            setPadding(0, dp(18), 0, 0)
        })
    }

    override fun onCreate(estado: Bundle?) {
        super.onCreate(estado)
        ajustes = Ajustes(this)
        muestra = Muestra(this, ajustes)
        columna = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20), dp(20), dp(20), dp(20))
        }
        componer()
        val poner = boton("Poner de fondo", true, ::poner).apply { textSize = 17f }
        setContentView(LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            fitsSystemWindows = true
            setBackgroundColor(Color.rgb(0x16, 0x17, 0x1A))
            addView(ScrollView(context).apply { addView(columna) }, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
            addView(poner, LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT).apply { setMargins(dp(20), dp(12), dp(20), dp(12)) })
        })
    }

    private fun avisar(t: String) = Toast.makeText(this, t, Toast.LENGTH_LONG).show()

    private fun elegir(cual: Int, tipo: String) = try {
        startActivityForResult(Intent(Intent.ACTION_GET_CONTENT).setType(tipo).addCategory(Intent.CATEGORY_OPENABLE), cual)
    } catch (_: ActivityNotFoundException) {
        avisar("Este móvil no tiene ninguna app para elegir imágenes.")
    }

    override fun onActivityResult(cual: Int, resultado: Int, datos: Intent?) {
        super.onActivityResult(cual, resultado, datos)
        val uri = datos?.data ?: return
        if (resultado != RESULT_OK) return
        if (!copiar(uri, if (cual == FONDO) ajustes.fondo else ajustes.recorte)) return avisar("No se ha podido abrir la imagen.")
        // El recorte anterior no encaja en la imagen nueva.
        if (cual == FONDO) ajustes.recorte.delete()
        ajustes.imagenNueva()
        componer()
    }

    private fun copiar(uri: Uri, destino: File): Boolean = try {
        val nuevo = File(filesDir, "nuevo")
        contentResolver.openInputStream(uri)!!.use { e -> nuevo.outputStream().use { e.copyTo(it) } }
        nuevo.renameTo(destino)
    } catch (_: Exception) {
        false
    }

    private fun poner() = try {
        startActivity(
            Intent(WallpaperManager.ACTION_CHANGE_LIVE_WALLPAPER)
                .putExtra(WallpaperManager.EXTRA_LIVE_WALLPAPER_COMPONENT, ComponentName(this, Fondo::class.java)),
        )
    } catch (_: ActivityNotFoundException) {
        avisar("Este móvil no admite fondos animados.")
    }

    override fun onResume() {
        super.onResume()
        muestra.invalidate()
        Actualizador.alAbrir(this, "danieldiaz06/personalizacion", "reloj-android")
    }

    override fun onStop() {
        super.onStop()
        Actualizador.alSalir(this)
    }

    private companion object {
        const val FONDO = 1
        const val RECORTE = 2
    }
}

/** El fondo en pequeño, tal como quedará. */
class Muestra(c: Context, private val a: Ajustes) : View(c) {
    private var escena: Escena? = null

    init {
        clipToOutline = true
        background = GradientDrawable().apply { cornerRadius = 40f; setColor(Color.BLACK) }
        contentDescription = "Vista previa"
    }

    fun renovar() {
        escena = null
        invalidate()
    }

    override fun onSizeChanged(w: Int, h: Int, ow: Int, oh: Int) = renovar()

    override fun onDraw(l: Canvas) {
        val e = escena ?: Escena(context, a, width, height).also { escena = it }
        e.dibujar(l, Calendar.getInstance())
    }
}
