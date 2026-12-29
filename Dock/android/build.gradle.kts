plugins {
    // Trae Kotlin incluido. La app no usa ninguna librería.
    id("com.android.application") version "9.3.1"
}

// GitHub Actions pone el número de compilación; en local es 1 y la app no se actualiza sola.
val compilacion = System.getenv("COMPILACION")?.toIntOrNull() ?: 1
val almacen = System.getenv("FIRMA_ARCHIVO")

android {
    namespace = "com.misapps.dock"
    compileSdk = 36

    defaultConfig {
        applicationId = "com.misapps.dock"
        minSdk = 26
        targetSdk = 36
        versionCode = compilacion
        versionName = "1.0.$compilacion"
    }
    signingConfigs {
        if (almacen != null) create("propia") {
            storeFile = file(almacen)
            storePassword = System.getenv("FIRMA_CLAVE")
            keyAlias = "agenda"
            keyPassword = System.getenv("FIRMA_CLAVE")
            storeType = "pkcs12"
        }
    }
    buildTypes {
        release {
            isMinifyEnabled = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
            signingConfig = signingConfigs.getByName(if (almacen != null) "propia" else "debug")
        }
    }
    lint {
        disable += setOf("SetTextI18n", "HardcodedText", "ScopedStorage")
    }
}
