package com.misapps.reloj

import android.app.Activity
import android.app.AlertDialog
import android.app.PendingIntent
import android.app.job.JobInfo
import android.app.job.JobParameters
import android.app.job.JobScheduler
import android.app.job.JobService
import android.content.BroadcastReceiver
import android.content.ComponentName
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import android.util.Log
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest
import kotlin.concurrent.thread

/**
 * Actualización automática desde las Releases de GitHub. Busca cada 6 horas al abrir la app, baja el
 * APK y comprueba su SHA-256. La primera vez Android pide confirmar; después (Android 12 o posterior)
 * se instala sola al salir de la app o, si no se abre, de noche con el móvil quieto y con Wi-Fi. Android solo acepta el APK si lleva la misma firma.
 */
object Actualizador {
    private const val CADA = 6 * 60 * 60 * 1000L
    private const val ETIQUETA = "Actualizador"
    private const val TRABAJO = 1
    @Volatile private var ocupado = false
    @Volatile private var lista: File? = null
    private var preguntado = false

    private fun carpeta(c: Context) = File(c.cacheDir, "actualizacion").apply { mkdirs() }

    private fun propia(c: Context): Long {
        val info = c.packageManager.getPackageInfo(c.packageName, 0)
        @Suppress("DEPRECATION")
        return if (Build.VERSION.SDK_INT >= 28) info.longVersionCode else info.versionCode.toLong()
    }

    /** La instaló ella misma: Android 12+ deja actualizarla sin preguntar. */
    private fun sinPreguntar(c: Context) = Build.VERSION.SDK_INT >= 31 &&
        c.packageManager.getInstallSourceInfo(c.packageName).installingPackageName == c.packageName

    /** Llamar desde onResume. [repo] es `usuario/repositorio`; [archivo], el nombre en actualizacion.json. */
    fun alAbrir(actividad: Activity, repo: String, archivo: String = "android") {
        // Compilada en local (versión 1): no se actualiza.
        if (propia(actividad) <= 1L) return
        programar(actividad, repo, archivo)
        lista?.let { preguntar(actividad, it); return }
        val prefs = actividad.getSharedPreferences("actualizador", Context.MODE_PRIVATE)
        if (ocupado || System.currentTimeMillis() - prefs.getLong("ultima", 0) < CADA) return
        ocupado = true
        val c = actividad.applicationContext
        thread(name = ETIQUETA) {
            try {
                val apk = bajar(c, "https://github.com/$repo/releases/latest/download", archivo)
                prefs.edit().putLong("ultima", System.currentTimeMillis()).apply()
                if (apk != null) {
                    lista = apk
                    actividad.runOnUiThread { preguntar(actividad, apk) }
                }
            } catch (e: Exception) {
                Log.w(ETIQUETA, "Actualización no disponible", e)
            } finally {
                ocupado = false
            }
        }
    }

    /** Una vez al día, sin abrir la app. */
    private fun programar(c: Context, repo: String, archivo: String) {
        val agenda = c.getSystemService(JobScheduler::class.java)
        if (agenda.getPendingJob(TRABAJO) != null) return
        val datos = android.os.PersistableBundle().apply { putString("repo", repo); putString("archivo", archivo) }
        agenda.schedule(
            JobInfo.Builder(TRABAJO, ComponentName(c, TrabajoActualizar::class.java))
                .setPeriodic(24 * 60 * 60 * 1000L)
                .setRequiredNetworkType(JobInfo.NETWORK_TYPE_UNMETERED)
                .setRequiresDeviceIdle(true)
                .setPersisted(true)
                .setExtras(datos)
                .build(),
        )
    }

    internal fun enSegundoPlano(c: Context, repo: String, archivo: String) {
        if (propia(c) <= 1L || !sinPreguntar(c) || ocupado) return
        ocupado = true
        try {
            bajar(c, "https://github.com/$repo/releases/latest/download", archivo)?.let { instalar(c, it).join() }
        } catch (e: Exception) {
            Log.w(ETIQUETA, "Actualización no disponible", e)
        } finally {
            ocupado = false
        }
    }

    /** Llamar desde onStop: si puede ser sin preguntar, se instala al salir. */
    fun alSalir(c: Context) {
        val apk = lista ?: return
        if (!sinPreguntar(c)) return
        lista = null
        instalar(c.applicationContext, apk)
    }

    private fun preguntar(a: Activity, apk: File) {
        if (preguntado || sinPreguntar(a) || a.isFinishing || a.isDestroyed) return
        preguntado = true
        AlertDialog.Builder(a)
            .setTitle("Hay una versión nueva")
            .setMessage("Ya está descargada. Android pide confirmarlo esta vez; las siguientes se instalarán solas.")
            .setPositiveButton("Actualizar") { _, _ -> lista = null; instalar(a.applicationContext, apk) }
            .setNegativeButton("Luego", null)
            .show()
    }

    private fun abrir(url: String): HttpURLConnection {
        val con = URL(url).openConnection() as HttpURLConnection
        con.connectTimeout = 20_000
        con.readTimeout = 30_000
        if (con.responseCode != 200) throw java.io.IOException("HTTP ${con.responseCode}")
        return con
    }

    private fun bajar(c: Context, base: String, archivo: String): File? {
        val json = JSONObject(abrir("$base/actualizacion.json").inputStream.bufferedReader().use { it.readText() })
        if (json.getLong("compilacion") <= propia(c)) return null
        val a = json.getJSONObject("archivos").optJSONObject(archivo) ?: return null
        val nombre = a.getString("nombre")
        require(Regex("[A-Za-z0-9._-]+").matches(nombre)) { "Nombre no válido" }
        val destino = File(carpeta(c), "nueva.apk")
        val suma = MessageDigest.getInstance("SHA-256")
        abrir("$base/$nombre").inputStream.use { entrada ->
            destino.outputStream().use { salida ->
                val b = ByteArray(64 * 1024)
                while (true) {
                    val n = entrada.read(b)
                    if (n < 0) break
                    suma.update(b, 0, n)
                    salida.write(b, 0, n)
                }
            }
        }
        val hex = suma.digest().joinToString("") { "%02x".format(it) }
        if (hex != a.getString("sha256")) {
            destino.delete()
            throw java.io.IOException("La descarga no coincide con su SHA-256")
        }
        return destino
    }

    private fun instalar(c: Context, apk: File) = thread(name = ETIQUETA) {
        try {
            val instalador = c.packageManager.packageInstaller
            val p = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL)
            p.setAppPackageName(c.packageName)
            if (Build.VERSION.SDK_INT >= 31) {
                p.setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
            }
            val id = instalador.createSession(p)
            instalador.openSession(id).use { s ->
                s.openWrite("app", 0, apk.length()).use { salida ->
                    apk.inputStream().use { it.copyTo(salida) }
                    s.fsync(salida)
                }
                val marcas = PendingIntent.FLAG_UPDATE_CURRENT or
                    (if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0)
                val aviso = PendingIntent.getBroadcast(c, id, Intent(c, ResultadoInstalacion::class.java), marcas)
                s.commit(aviso.intentSender)
            }
        } catch (e: Exception) {
            Log.w(ETIQUETA, "No se pudo instalar", e)
        }
    }
}

class TrabajoActualizar : JobService() {
    override fun onStartJob(p: JobParameters): Boolean {
        val repo = p.extras.getString("repo") ?: return false
        val archivo = p.extras.getString("archivo") ?: return false
        thread(name = "Actualizador") {
            Actualizador.enSegundoPlano(applicationContext, repo, archivo)
            jobFinished(p, false)
        }
        return true
    }

    override fun onStopJob(p: JobParameters) = false
}

/** Respuesta del instalador: si Android quiere confirmación, enseña su pantalla. */
class ResultadoInstalacion : BroadcastReceiver() {
    override fun onReceive(c: Context, i: Intent) {
        when (val estado = i.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                @Suppress("DEPRECATION")
                val pantalla = i.getParcelableExtra<Intent>(Intent.EXTRA_INTENT) ?: return
                c.startActivity(pantalla.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            }
            PackageInstaller.STATUS_SUCCESS -> Unit
            else -> Log.w("Actualizador", "Instalación $estado: ${i.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE)}")
        }
    }
}
