package com.misapps.reloj

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.SharedPreferences
import android.service.wallpaper.WallpaperService
import android.view.SurfaceHolder
import java.util.Calendar

/** Se dibuja una vez por minuto, y solo mientras se ve: no gasta batería entre medias. */
class Fondo : WallpaperService() {
    override fun onCreateEngine(): Engine = Motor()

    private inner class Motor : Engine(), SharedPreferences.OnSharedPreferenceChangeListener {
        private val ajustes = Ajustes(this@Fondo)
        private var escena: Escena? = null
        private var ancho = 0
        private var alto = 0
        private var escuchando = false

        private val minuto = object : BroadcastReceiver() {
            override fun onReceive(c: Context, i: Intent) = pintar()
        }

        override fun onCreate(s: SurfaceHolder) {
            super.onCreate(s)
            ajustes.p.registerOnSharedPreferenceChangeListener(this)
        }

        override fun onSurfaceChanged(s: SurfaceHolder, formato: Int, w: Int, h: Int) {
            super.onSurfaceChanged(s, formato, w, h)
            ancho = w
            alto = h
            escena = null
            pintar()
        }

        override fun onSurfaceRedrawNeeded(s: SurfaceHolder) = pintar()

        override fun onVisibilityChanged(visible: Boolean) {
            escuchar(visible)
            if (visible) pintar()
        }

        private fun escuchar(si: Boolean) {
            if (si == escuchando) return
            escuchando = si
            if (si) {
                registerReceiver(minuto, IntentFilter(Intent.ACTION_TIME_TICK).apply {
                    addAction(Intent.ACTION_TIME_CHANGED)
                    addAction(Intent.ACTION_TIMEZONE_CHANGED)
                })
            } else {
                unregisterReceiver(minuto)
            }
        }

        override fun onSharedPreferenceChanged(p: SharedPreferences, clave: String?) {
            escena = null
            pintar()
        }

        private fun pintar() {
            if (ancho == 0 || !surfaceHolder.surface.isValid) return
            val e = escena ?: Escena(this@Fondo, ajustes, ancho, alto).also { escena = it }
            val l = surfaceHolder.lockCanvas() ?: return
            try {
                e.dibujar(l, Calendar.getInstance())
            } finally {
                surfaceHolder.unlockCanvasAndPost(l)
            }
        }

        override fun onDestroy() {
            escuchar(false)
            ajustes.p.unregisterOnSharedPreferenceChangeListener(this)
            super.onDestroy()
        }
    }
}
