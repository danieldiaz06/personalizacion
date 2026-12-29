package com.misapps.dock

import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.LauncherActivityInfo
import android.content.pm.LauncherApps
import android.graphics.Bitmap
import android.graphics.Canvas
import android.graphics.Color
import android.graphics.LinearGradient
import android.graphics.Paint
import android.graphics.Path
import android.graphics.RectF
import android.graphics.Shader
import android.graphics.drawable.AdaptiveIconDrawable
import android.graphics.drawable.Drawable
import android.net.Uri
import android.os.Process
import android.provider.MediaStore
import java.text.Normalizer

class App(val sitio: ComponentName, val nombre: String, private val info: LauncherActivityInfo) {
    val id: String = sitio.flattenToShortString()
    val categoria: Int get() = info.applicationInfo.category
    private var hecho: Bitmap? = null

    fun icono(lado: Int): Bitmap = hecho?.takeIf { it.width == lado } ?: Iconos.dibujar(info.getIcon(0), lado).also { hecho = it }
}

/** Las apps del móvil y las que están en el Dock. */
class Apps(private val c: Context) {
    val sistema = c.getSystemService(LauncherApps::class.java)!!
    private val p = c.getSharedPreferences("dock", Context.MODE_PRIVATE)
    var todas: List<App> = emptyList()
        private set

    fun leer() {
        val antes = todas.associateBy { it.id }
        todas = sistema.getActivityList(null, Process.myUserHandle())
            .filter { it.componentName.packageName != c.packageName }
            // Las que no han cambiado de nombre se quedan como están, con su icono ya hecho.
            .map { i -> App(i.componentName, i.label.toString(), i).let { n -> antes[n.id]?.takeIf { it.nombre == n.nombre } ?: n } }
            .sortedBy { simple(it.nombre) }
        if (!p.contains("fijas")) fijas = deSerie()
    }

    /** Tras actualizarse una app puede haber cambiado su icono. */
    fun olvidar(paquete: String) {
        todas = todas.filter { it.sitio.packageName != paquete }
        leer()
    }

    var fijas: List<String>
        get() = p.getString("fijas", "")!!.split("\n").filter { it.isNotEmpty() }
        set(v) = p.edit().putString("fijas", v.joinToString("\n")).apply()

    fun delDock(): List<App> = fijas.mapNotNull { id -> todas.find { it.id == id } }

    /** Teléfono, mensajes, navegador y cámara: los que el móvil tenga puestos por defecto. */
    private fun deSerie(): List<String> = listOf(
        Intent(Intent.ACTION_DIAL),
        Intent(Intent.ACTION_SENDTO, Uri.parse("smsto:")),
        Intent(Intent.ACTION_VIEW, Uri.parse("https://example.com")),
        Intent(MediaStore.INTENT_ACTION_STILL_IMAGE_CAMERA),
    ).mapNotNull { i -> i.resolveActivity(c.packageManager)?.packageName }
        .mapNotNull { paquete -> todas.find { it.sitio.packageName == paquete }?.id }
        .distinct()

    /** Ya se ha ofrecido buscar en los archivos: no se insiste. */
    var archivosOfrecidos: Boolean
        get() = p.getBoolean("archivos", false)
        set(v) = p.edit().putBoolean("archivos", v).apply()

    companion object {
        const val MAXIMO = 5

        /** Minúsculas y sin acentos, para buscar y ordenar. */
        fun simple(t: String): String = Normalizer.normalize(t.lowercase(), Normalizer.Form.NFD).replace(Regex("\\p{Mn}+"), "")
    }
}

/** Todos con la forma de macOS, como en el Dock de Windows. */
object Iconos {
    private fun forma(n: Float) = Path().apply { addRoundRect(RectF(0f, 0f, n, n), n * 0.225f, n * 0.225f, Path.Direction.CW) }

    fun dibujar(d: Drawable, lado: Int): Bitmap {
        val n = lado.toFloat()
        val b = Bitmap.createBitmap(lado, lado, Bitmap.Config.ARGB_8888)
        val l = Canvas(b)
        if (d is AdaptiveIconDrawable) {
            // Las capas traen un margen de más: lo visible es el centro (72 de 108).
            val capas = Bitmap.createBitmap(lado, lado, Bitmap.Config.ARGB_8888)
            val c = Canvas(capas)
            val m = lado / 4
            for (capa in listOfNotNull(d.background, d.foreground)) {
                capa.setBounds(-m, -m, lado + m, lado + m)
                capa.draw(c)
            }
            pegar(l, capas, n)
        } else {
            placa(l, n)
            val m = (lado * 0.13f).toInt()
            d.setBounds(m, m, lado - m, lado - m)
            d.draw(l)
        }
        return b
    }

    /** Con un sombreado en vez de un recorte, el borde sale suave. */
    private fun pegar(l: Canvas, capas: Bitmap, n: Float) = l.drawPath(
        forma(n),
        Paint(Paint.ANTI_ALIAS_FLAG).apply { shader = android.graphics.BitmapShader(capas, Shader.TileMode.CLAMP, Shader.TileMode.CLAMP) },
    )

    private fun placa(l: Canvas, n: Float) = l.drawPath(
        forma(n),
        Paint(Paint.ANTI_ALIAS_FLAG).apply { shader = LinearGradient(0f, 0f, 0f, n, Color.rgb(0x4A, 0x4B, 0x51), Color.rgb(0x2C, 0x2D, 0x31), Shader.TileMode.CLAMP) },
    )

    /** Una hoja, para los archivos. */
    fun hoja(lado: Int): Bitmap = simbolo(lado) { l, n, p ->
        p.color = Color.rgb(0xE6, 0xE7, 0xEA)
        l.drawRoundRect(n * 0.17f, n * 0.06f, n * 0.83f, n * 0.94f, n * 0.1f, n * 0.1f, p)
        p.color = Color.rgb(0x8A, 0x8D, 0x94)
        for (i in 0..3) (n * (0.26f + 0.15f * i)).let { y -> l.drawRect(n * 0.3f, y, n * if (i == 3) 0.54f else 0.7f, y + n * 0.06f, p) }
    }

    fun lupa(lado: Int): Bitmap = simbolo(lado) { l, n, p ->
        p.color = Color.rgb(0xA9, 0xAD, 0xB4)
        p.style = Paint.Style.STROKE
        p.strokeCap = Paint.Cap.ROUND
        p.strokeWidth = n * 0.08f
        l.drawCircle(n * 0.43f, n * 0.43f, n * 0.27f, p)
        l.drawLine(n * 0.63f, n * 0.63f, n * 0.85f, n * 0.85f, p)
    }

    private fun simbolo(lado: Int, f: (Canvas, Float, Paint) -> Unit): Bitmap =
        Bitmap.createBitmap(lado, lado, Bitmap.Config.ARGB_8888).also { f(Canvas(it), lado.toFloat(), Paint(Paint.ANTI_ALIAS_FLAG)) }

    /** El botón del menú: nueve puntos. */
    fun menu(lado: Int): Bitmap {
        val n = lado.toFloat()
        val b = Bitmap.createBitmap(lado, lado, Bitmap.Config.ARGB_8888)
        val l = Canvas(b)
        placa(l, n)
        val p = Paint(Paint.ANTI_ALIAS_FLAG).apply { color = Color.rgb(0xE6, 0xE7, 0xEA) }
        for (x in -1..1) for (y in -1..1) l.drawCircle(n / 2 + x * n * 0.18f, n / 2 + y * n * 0.18f, n * 0.055f, p)
        return b
    }
}
