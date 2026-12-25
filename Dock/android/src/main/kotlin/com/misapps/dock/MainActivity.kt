package com.misapps.dock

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
import android.widget.GridView
import android.widget.ImageView
import android.widget.LinearLayout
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
    private lateinit var rejilla: Rejilla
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
            hint = "Buscar apps"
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
                rejilla.lista.firstOrNull()?.let { abrir(it, this) }
                true
            }
            addTextChangedListener(object : TextWatcher {
                override fun beforeTextChanged(s: CharSequence, a: Int, b: Int, c: Int) = Unit
                override fun onTextChanged(s: CharSequence, a: Int, b: Int, c: Int) = Unit
                override fun afterTextChanged(s: Editable) = rejilla.poner(apps.buscar(s.toString()))
            })
        }
        rejilla = Rejilla()
        val vacio = TextView(this).apply {
            text = "Ninguna app con ese nombre."
            textSize = 15f
            setTextColor(0xFFA9ADB4.toInt())
            gravity = Gravity.CENTER_HORIZONTAL
            setPadding(0, dp(32), 0, 0)
        }
        val cuadro = GridView(this).apply {
            numColumns = GridView.AUTO_FIT
            columnWidth = dp(84)
            stretchMode = GridView.STRETCH_COLUMN_WIDTH
            verticalSpacing = dp(8)
            isVerticalScrollBarEnabled = false
            clipToPadding = false
            setPadding(0, dp(12), 0, dp(12))
            adapter = rejilla
            emptyView = vacio
            setOnItemClickListener { _, v, i, _ -> abrir(rejilla.lista[i], v) }
            setOnItemLongClickListener { _, v, i, _ -> opciones(rejilla.lista[i], v); true }
        }
        menu = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            background = placa(0xF5202125.toInt(), 28)
            setPadding(dp(16), dp(16), dp(16), 0)
            isClickable = true
            visibility = View.GONE
            addView(buscador, LinearLayout.LayoutParams(MATCH_PARENT, dp(50)))
            addView(FrameLayout(context).apply { addView(cuadro); addView(vacio) }, LinearLayout.LayoutParams(MATCH_PARENT, 0, 1f))
        }
    }

    private inner class Rejilla : BaseAdapter() {
        var lista: List<App> = emptyList()
            private set

        fun poner(l: List<App>) {
            lista = l
            notifyDataSetChanged()
        }

        override fun getCount() = lista.size
        override fun getItem(i: Int) = lista[i]
        override fun getItemId(i: Int) = i.toLong()

        override fun getView(i: Int, antes: View?, padre: ViewGroup): View {
            val v = antes as? LinearLayout ?: LinearLayout(this@MainActivity).apply {
                orientation = LinearLayout.VERTICAL
                gravity = Gravity.CENTER_HORIZONTAL
                setPadding(dp(4), dp(8), dp(4), dp(8))
                addView(ImageView(context), LinearLayout.LayoutParams(dp(56), dp(56)))
                addView(TextView(context).apply {
                    textSize = 13f
                    setTextColor(0xFFF2F2F4.toInt())
                    maxLines = 1
                    ellipsize = TextUtils.TruncateAt.END
                    gravity = Gravity.CENTER
                    setPadding(0, dp(6), 0, 0)
                })
            }
            (v.getChildAt(0) as ImageView).setImageBitmap(lista[i].icono(dp(56)))
            (v.getChildAt(1) as TextView).text = lista[i].nombre
            return v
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
        rejilla.poner(apps.buscar(buscador.text.toString()))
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
        getMenu().add("Ajustes del móvil").setOnMenuItemClickListener { ir(Intent(Settings.ACTION_SETTINGS)); true }
    }.show()

    private fun ir(i: Intent) = try {
        startActivity(i)
    } catch (_: ActivityNotFoundException) {
        avisar("Este móvil no tiene esa pantalla.")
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
