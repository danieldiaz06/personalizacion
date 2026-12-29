package com.misapps.dock

import android.Manifest
import android.app.Activity
import android.app.role.RoleManager
import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.content.pm.LauncherApps
import android.content.pm.PackageManager
import android.graphics.Bitmap
import android.graphics.Color
import android.graphics.drawable.GradientDrawable
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Process
import android.os.UserHandle
import android.provider.Settings
import android.text.Editable
import android.text.TextUtils
import android.text.TextWatcher
import android.util.TypedValue
import android.view.GestureDetector
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.view.ViewGroup.LayoutParams.MATCH_PARENT
import android.view.ViewGroup.LayoutParams.WRAP_CONTENT
import android.view.inputmethod.EditorInfo
import android.view.inputmethod.InputMethodManager
import android.widget.BaseAdapter
import android.widget.EditText
import android.widget.FrameLayout
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.ListView
import android.widget.PopupMenu
import android.widget.TextView
import android.widget.Toast
import kotlin.math.abs
import kotlin.math.min

/** La pantalla de inicio: el fondo, el Dock abajo y el menú de apps. */
class MainActivity : Activity() {
    private lateinit var apps: Apps
    private lateinit var raiz: FrameLayout
    private lateinit var dock: LinearLayout
    private lateinit var menu: LinearLayout
    private lateinit var buscador: EditText
    private lateinit var lista: Lista
    private lateinit var cuadro: ListView
    private lateinit var buscar: Buscar
    private lateinit var aviso: TextView

    private fun dp(n: Int) = TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, n.toFloat(), resources.displayMetrics).toInt()

    private fun placa(color: Int, radio: Int, borde: Boolean = true) = GradientDrawable().apply {
        cornerRadius = dp(radio).toFloat()
        setColor(color)
        if (borde) setStroke(1, 0x38FFFFFF)
    }

    private val cambios = object : LauncherApps.Callback() {
        override fun onPackageAdded(paquete: String, u: UserHandle) = renovar(paquete)
        override fun onPackageChanged(paquete: String, u: UserHandle) = renovar(paquete)
        override fun onPackageRemoved(paquete: String, u: UserHandle) = renovar(paquete)
        override fun onPackagesAvailable(p: Array<String>, u: UserHandle, r: Boolean) = p.forEach(::renovar)
        override fun onPackagesUnavailable(p: Array<String>, u: UserHandle, r: Boolean) = p.forEach(::renovar)
    }

    private fun renovar(paquete: String) {
        apps.olvidar(paquete)
        componer()
    }

    override fun onCreate(estado: Bundle?) {
        super.onCreate(estado)
        apps = Apps(this).apply { leer() }
        buscar = Buscar(this, apps)
        apps.sistema.registerCallback(cambios)

        dock = LinearLayout(this).apply {
            gravity = Gravity.CENTER
            background = placa(0xD9242529.toInt(), 28)
            setPadding(dp(10), dp(10), dp(10), dp(10))
        }
        aviso = TextView(this).apply {
            text = "Usar Dock como pantalla de inicio"
            textSize = 15f
            setTextColor(Color.WHITE)
            gravity = Gravity.CENTER
            minHeight = dp(48)
            setPadding(dp(20), 0, dp(20), 0)
            background = placa(0xF00A6CDB.toInt(), 24, false)
            setOnClickListener { pedirInicio() }
        }
        montarMenu()
        raiz = FrameLayout(this).apply {
            addView(aviso, FrameLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT, Gravity.CENTER))
            addView(dock, FrameLayout.LayoutParams(WRAP_CONTENT, WRAP_CONTENT, Gravity.BOTTOM or Gravity.CENTER_HORIZONTAL).apply { bottomMargin = dp(10) })
            addView(menu, FrameLayout.LayoutParams(MATCH_PARENT, MATCH_PARENT).apply { setMargins(dp(8), dp(8), dp(8), dp(8)) })
            contentDescription = "Escritorio"
            val gestos = GestureDetector(this@MainActivity, Gestos())
            @Suppress("ClickableViewAccessibility")
            setOnTouchListener { _, e -> gestos.onTouchEvent(e) }
            // Incluye el teclado, así el menú se queda por encima de él.
            @Suppress("DEPRECATION")
            setOnApplyWindowInsetsListener { v, i ->
                v.setPadding(i.systemWindowInsetLeft, i.systemWindowInsetTop, i.systemWindowInsetRight, i.systemWindowInsetBottom)
                i
            }
        }
        @Suppress("DEPRECATION")
        raiz.systemUiVisibility = View.SYSTEM_UI_FLAG_LAYOUT_STABLE or View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN or View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION
        setContentView(raiz)
        componer()
    }

    private fun montarMenu() {
        buscador = EditText(this).apply {
            hint = "Buscar apps, ajustes y archivos"
            textSize = 17f
            setTextColor(Color.WHITE)
            setHintTextColor(0xFFA9ADB4.toInt())
            background = placa(0x22FFFFFF, 14, false)
            setPadding(dp(16), 0, dp(16), 0)
            isSingleLine = true
            imeOptions = EditorInfo.IME_ACTION_GO or EditorInfo.IME_FLAG_NO_EXTRACT_UI
            inputType = EditorInfo.TYPE_CLASS_TEXT or EditorInfo.TYPE_TEXT_FLAG_NO_SUGGESTIONS
            // Intro abre la primera.
            setOnEditorActionListener { _, _, _ ->
                lista.primera?.invoke(this)
                true
            }
            addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence, a: Int, b: Int, c: Int) = Unit
                override fun onTextChanged(s: CharSequence, a: Int, b: Int, c: Int) = Unit
                override fun afterTextChanged(s: Editable) = rellenar(true)
            })
        }
        lista = Lista()
        cuadro = ListView(this).apply {
            divider = null
            isVerticalScrollBarEnabled = false
            clipToPadding = false
            setPadding(0, dp(12), 0, dp(12))
            selector = android.graphics.drawable.ColorDrawable(Color.TRANSPARENT)
            itemsCanFocus = true
            adapter = lista
            // Al girar el móvil caben más o menos apps en cada fila.
            addOnLayoutChangeListener { _, i, _, d, _, ai, _, ad, _ -> if (d - i != ad - ai) post { rellenar(false) } }
        }
        menu = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = placa(0xF5202125.toInt(), 28)
            setPadding(dp(16), dp(16), dp(16), 0)
            isClickable = true
            visibility = View.GONE
            addView(buscador, LinearLayout.LayoutParams(MATCH_PARENT, dp(50)))
            addView(cuadro, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
        }
    }

    /** Lo que sale en el menú: títulos, filas de apps y resultados de una línea. */
    private sealed interface Fila {
        class Titulo(val texto: String) : Fila
        class Varias(val apps: List<App>) : Fila
        class Linea(val texto: String, val donde: String, val icono: Bitmap?, val abrir: (View) -> Unit) : Fila
    }

    private fun rellenar(arriba: Boolean) {
        val columnas = ((if (cuadro.width > 0) cuadro.width else resources.displayMetrics.widthPixels - dp(48)) / dp(84)).coerceAtLeast(1)
        val t = buscador.text.toString().trim()
        val f = ArrayList<Fila>()
        fun apps(l: List<App>) = l.chunked(columnas).mapTo(f) { Fila.Varias(it) }
        if (t.isEmpty()) {
            apps(apps.todas)
        } else {
            val r = buscar.buscar(t, columnas)
            val lado = dp(28)
            fun seccion(titulo: String, l: List<Fila.Linea>) {
                if (l.isNotEmpty()) f += Fila.Titulo(titulo)
                f += l
            }
            fun de(paquete: String?) = apps.todas.find { it.sitio.packageName == paquete }
            // Algunas pantallas son de otro paquete sin icono propio.
            val losAjustes by lazy { de(packageManager.resolveActivity(Intent(Settings.ACTION_SETTINGS), 0)?.activityInfo?.packageName) }
            fun ajustes() = seccion("Ajustes", r.ajustes.map { a ->
                Fila.Linea(a.texto, "", (de(a.paquete) ?: losAjustes)?.icono(dp(56))) { ir(a.intento) }
            })
            if (r.ajustesAntes) ajustes()
            if (r.apps.isNotEmpty()) f += Fila.Titulo("Apps")
            apps(r.apps)
            seccion("En tus apps", r.atajos.map { a -> Fila.Linea(a.texto, a.app.nombre, a.app.icono(dp(56))) { abrirAtajo(a, it) } })
            if (!r.ajustesAntes) ajustes()
            seccion("Archivos", r.archivos.map { a -> Fila.Linea(a.texto, a.carpeta, Iconos.hoja(lado)) { abrirArchivo(a) } })
            if (!buscar.puedeArchivos() && !apps.archivosOfrecidos) seccion("Archivos", listOf(Fila.Linea("Buscar también en mis archivos", "Pide permiso", Iconos.hoja(lado)) { pedirArchivos() }))
            seccion("Internet", listOf(Fila.Linea("Buscar «$t» en Google", "", Iconos.lupa(lado)) { ir(Intent(Intent.ACTION_VIEW, Uri.parse("https://www.google.com/search?q=" + Uri.encode(t)))) }))
        }
        lista.poner(f, columnas)
        if (arriba) cuadro.setSelection(0)
    }

    private inner class Lista : BaseAdapter() {
        private var filas: List<Fila> = emptyList()
        private var columnas = 1

        /** Lo que abre Intro. */
        val primera: ((View) -> Unit)?
            get() = filas.firstNotNullOfOrNull { f ->
                when (f) {
                    is Fila.Titulo -> null
                    is Fila.Varias -> { v: View -> abrir(f.apps[0], v) }
                    is Fila.Linea -> f.abrir
                }
            }

        fun poner(f: List<Fila>, c: Int) {
            filas = f
            columnas = c
            notifyDataSetChanged()
        }

        override fun getCount() = filas.size
        override fun getItem(i: Int) = filas[i]
        override fun getItemId(i: Int) = i.toLong()
        override fun getViewTypeCount() = 3
        override fun getItemViewType(i: Int) = when (filas[i]) {
            is Fila.Titulo -> 0
            is Fila.Varias -> 1
            is Fila.Linea -> 2
        }
        override fun areAllItemsEnabled() = false
        override fun isEnabled(i: Int) = false

        override fun getView(i: Int, antes: View?, padre: ViewGroup): View = when (val f = filas[i]) {
            is Fila.Titulo -> (antes as? TextView ?: rotulo(13f, 0xFFA9ADB4.toInt()).apply { setPadding(dp(8), dp(12), dp(8), dp(6)) }).apply { text = f.texto }
            is Fila.Varias -> varias(f, antes as? LinearLayout)
            is Fila.Linea -> linea(f, antes as? LinearLayout)
        }

        private fun rotulo(tam: Float, color: Int) = TextView(this@MainActivity).apply {
            textSize = tam
            setTextColor(color)
            maxLines = 1
            ellipsize = TextUtils.TruncateAt.END
        }

        private fun pulsable(v: View) = v.apply {
            isFocusable = true
            background = android.graphics.drawable.RippleDrawable(android.content.res.ColorStateList.valueOf(0x33FFFFFF), null, placa(Color.WHITE, 14, false))
        }

        private fun varias(f: Fila.Varias, antes: LinearLayout?): View {
            val v = antes?.takeIf { it.childCount == columnas } ?: LinearLayout(this@MainActivity).apply {
                repeat(columnas) {
                    addView(pulsable(LinearLayout(context).apply {
                        orientation = LinearLayout.VERTICAL
                        gravity = Gravity.CENTER_HORIZONTAL
                        setPadding(dp(4), dp(8), dp(4), dp(8))
                        addView(ImageView(context), LinearLayout.LayoutParams(dp(56), dp(56)))
                        addView(rotulo(13f, 0xFFF2F2F4.toInt()).apply { gravity = Gravity.CENTER; setPadding(0, dp(6), 0, 0) })
                    }), LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f).apply { bottomMargin = dp(8) })
                }
            }
            for (n in 0 until columnas) {
                val celda = v.getChildAt(n) as LinearLayout
                val a = f.apps.getOrNull(n)
                celda.visibility = if (a == null) View.INVISIBLE else View.VISIBLE
                if (a == null) continue
                (celda.getChildAt(0) as ImageView).setImageBitmap(a.icono(dp(56)))
                (celda.getChildAt(1) as TextView).text = a.nombre
                celda.setOnClickListener { abrir(a, it) }
                celda.setOnLongClickListener { opciones(a, it); true }
            }
            return v
        }

        private fun linea(f: Fila.Linea, antes: LinearLayout?): View {
            val v = antes ?: LinearLayout(this@MainActivity).apply {
                addView(pulsable(LinearLayout(context).apply {
                    gravity = Gravity.CENTER_VERTICAL
                    minimumHeight = dp(50)
                    setPadding(dp(8), 0, dp(8), 0)
                    addView(ImageView(context), LinearLayout.LayoutParams(dp(28), dp(28)))
                    addView(rotulo(15f, 0xFFF2F2F4.toInt()).apply { setPadding(dp(12), 0, dp(8), 0) }, LinearLayout.LayoutParams(0, WRAP_CONTENT, 1f))
                    addView(rotulo(13f, 0xFFA9ADB4.toInt()).apply { maxWidth = dp(120) })
                }), LinearLayout.LayoutParams(MATCH_PARENT, WRAP_CONTENT))
            }
            val c = v.getChildAt(0) as LinearLayout
            (c.getChildAt(0) as ImageView).setImageBitmap(f.icono)
            (c.getChildAt(1) as TextView).text = f.texto
            (c.getChildAt(2) as TextView).text = f.donde
            c.setOnClickListener { f.abrir(it) }
            return v
        }
    }

    private fun abrirAtajo(a: Cosa.Atajo, v: View) = try {
        apps.sistema.startShortcut(a.info, null, android.app.ActivityOptions.makeScaleUpAnimation(v, 0, 0, v.width, v.height).toBundle())
    } catch (_: Exception) {
        avisar("No se ha podido abrir «${a.texto}».")
    }

    private fun abrirArchivo(a: Cosa.Archivo) = try {
        startActivity(Intent(Intent.ACTION_VIEW).setDataAndType(a.uri, a.tipo).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK))
    } catch (_: ActivityNotFoundException) {
        avisar("No hay ninguna app que abra «${a.texto}».")
    } catch (_: SecurityException) {
        avisar("No se ha podido abrir «${a.texto}».")
    }

    /** Buscar por el nombre de los archivos es opcional: sin el permiso, lo demás funciona igual. */
    private fun pedirArchivos() {
        apps.archivosOfrecidos = true
        if (Build.VERSION.SDK_INT >= 30) {
            ir(Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:$packageName")))
        } else {
            requestPermissions(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE), 2)
        }
    }

    /** Coloca los iconos del Dock. */
    private fun componer() {
        val fijas = apps.delDock()
        val ancho = min(resources.displayMetrics.widthPixels, resources.displayMetrics.heightPixels)
        val hueco = dp(10)
        val lado = min(dp(56), (ancho - dp(40) - hueco * (fijas.size + 1)) / (fijas.size + 1))
        dock.removeAllViews()
        fun poner(b: Bitmap, nombre: String, alPulsar: (View) -> Unit, alMantener: (View) -> Unit) {
            val v = ImageView(this).apply {
                setImageBitmap(b)
                contentDescription = nombre
                isFocusable = true
                setOnClickListener { rebotar(it); alPulsar(it) }
                setOnLongClickListener { alMantener(it); true }
            }
            dock.addView(v, LinearLayout.LayoutParams(lado, lado).apply { setMargins(hueco / 2, 0, hueco / 2, 0) })
        }
        poner(Iconos.menu(lado), "Apps", { abrirMenu() }, { ajustes(it) })
        for (a in fijas) poner(a.icono(lado), a.nombre, { abrir(a, it) }, { opciones(a, it) })
        rellenar(false)
    }

    private fun rebotar(v: View) {
        v.animate().scaleX(1.18f).scaleY(1.18f).setDuration(90).withEndAction { v.animate().scaleX(1f).scaleY(1f).setDuration(140) }
    }

    private fun abrir(a: App, v: View) = try {
        apps.sistema.startMainActivity(a.sitio, Process.myUserHandle(), null, android.app.ActivityOptions.makeScaleUpAnimation(v, 0, 0, v.width, v.height).toBundle())
    } catch (_: Exception) {
        avisar("No se ha podido abrir ${a.nombre}.")
    }

    private fun avisar(t: String) = Toast.makeText(this, t, Toast.LENGTH_LONG).show()

    private fun opciones(a: App, v: View) = PopupMenu(this, v).apply {
        val fija = a.id in apps.fijas
        getMenu().add(if (fija) "Quitar del Dock" else "Añadir al Dock").setOnMenuItemClickListener {
            when {
                fija -> apps.fijas -= a.id
                apps.delDock().size >= Apps.MAXIMO -> avisar("En el Dock caben ${Apps.MAXIMO} apps. Quita antes una.")
                else -> apps.fijas = apps.delDock().map { it.id } + a.id
            }
            componer()
            true
        }
        if (fija && apps.delDock().firstOrNull()?.id != a.id) getMenu().add("Mover a la izquierda").setOnMenuItemClickListener {
            val l = apps.delDock().map { it.id }.toMutableList()
            val i = l.indexOf(a.id)
            l.add(i - 1, l.removeAt(i))
            apps.fijas = l
            componer()
            true
        }
        getMenu().add("Información").setOnMenuItemClickListener {
            apps.sistema.startAppDetailsActivity(a.sitio, Process.myUserHandle(), null, null)
            true
        }
        getMenu().add("Desinstalar").setOnMenuItemClickListener {
            ir(Intent(Intent.ACTION_DELETE, Uri.parse("package:${a.sitio.packageName}")))
            true
        }
    }.show()

    private fun ajustes(v: View) = PopupMenu(this, v, Gravity.CENTER).apply {
        getMenu().add("Cambiar el fondo").setOnMenuItemClickListener { ir(Intent.createChooser(Intent(Intent.ACTION_SET_WALLPAPER), "Fondo de pantalla")); true }
        getMenu().add("Elegir la pantalla de inicio").setOnMenuItemClickListener { ir(Intent(Settings.ACTION_HOME_SETTINGS)); true }
        if (!buscar.puedeArchivos()) getMenu().add("Buscar en mis archivos").setOnMenuItemClickListener { pedirArchivos(); true }
        getMenu().add("Ajustes del móvil").setOnMenuItemClickListener { ir(Intent(Settings.ACTION_SETTINGS)); true }
    }.show()

    private fun ir(i: Intent) = try {
        startActivity(i)
    } catch (_: ActivityNotFoundException) {
        avisar("Este móvil no tiene esa pantalla.")
    } catch (_: SecurityException) {
        avisar("Este móvil no deja abrir esa pantalla.")
    }

    private inner class Gestos : GestureDetector.SimpleOnGestureListener() {
        override fun onDown(e: MotionEvent) = true
        override fun onLongPress(e: MotionEvent) = ajustes(aviso)
        override fun onFling(a: MotionEvent?, b: MotionEvent, vx: Float, vy: Float): Boolean {
            if (vy < -dp(400) && abs(vy) > abs(vx)) abrirMenu()
            return true
        }
    }

    private fun abrirMenu() {
        buscador.setText("")
        // Los accesos directos y los archivos cambian: se vuelven a leer mientras se escribe.
        buscar.leer { if (menu.visibility == View.VISIBLE && buscador.text.isNotBlank()) rellenar(false) }
        menu.visibility = View.VISIBLE
        menu.alpha = 0f
        menu.translationY = dp(40).toFloat()
        menu.animate().alpha(1f).translationY(0f).setDuration(160)
        dock.visibility = View.INVISIBLE
    }

    private fun cerrarMenu() {
        menu.animate().cancel()
        menu.visibility = View.GONE
        dock.visibility = View.VISIBLE
        buscador.clearFocus()
        getSystemService(InputMethodManager::class.java).hideSoftInputFromWindow(menu.windowToken, 0)
    }

    /** Pulsar Inicio estando ya en el inicio. */
    override fun onNewIntent(i: Intent) {
        super.onNewIntent(i)
        cerrarMenu()
    }

    @Deprecated("El gesto de volver nuevo necesita AndroidX en versiones anteriores a Android 13")
    override fun onBackPressed() {
        // Del inicio no se sale con «atrás».
        if (menu.visibility == View.VISIBLE) cerrarMenu()
    }

    private fun esInicio(): Boolean {
        val i = Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_HOME)
        return packageManager.resolveActivity(i, PackageManager.MATCH_DEFAULT_ONLY)?.activityInfo?.packageName == packageName
    }

    private fun pedirInicio() {
        val rol = if (Build.VERSION.SDK_INT >= 29) getSystemService(Context.ROLE_SERVICE) as? RoleManager else null
        if (rol != null && Build.VERSION.SDK_INT >= 29 && rol.isRoleAvailable(RoleManager.ROLE_HOME)) {
            @Suppress("DEPRECATION")
            startActivityForResult(rol.createRequestRoleIntent(RoleManager.ROLE_HOME), 1)
        } else {
            ir(Intent(Settings.ACTION_HOME_SETTINGS))
        }
    }

    override fun onResume() {
        super.onResume()
        aviso.visibility = if (esInicio()) View.INVISIBLE else View.VISIBLE
        Actualizador.alAbrir(this, "danieldiaz06/personalizacion", "dock-android")
    }

    override fun onStop() {
        super.onStop()
        cerrarMenu()
        Actualizador.alSalir(this)
    }

    override fun onDestroy() {
        apps.sistema.unregisterCallback(cambios)
        super.onDestroy()
    }
}
