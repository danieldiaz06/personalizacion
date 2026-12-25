//! Leer, poner y devolver el fondo de cada escritorio, con sus propias herramientas.

use crate::ajustes::datos;
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

pub enum Escritorio {
    /// GNOME y los que usan su mismo ajuste (Ubuntu, Budgie, Pantheon...), Cinnamon y MATE: esquema y claves.
    Gsettings(&'static str, &'static [&'static str]),
    Plasma,
    /// Las propiedades «last-image» de cada pantalla.
    Xfce(Vec<String>),
    /// Sway y otros con wlr-layer-shell.
    Swaybg,
    Feh,
}

fn salida(programa: &str, argumentos: &[&str]) -> Option<String> {
    let r = Command::new(programa).args(argumentos).stderr(Stdio::null()).output().ok()?;
    r.status.success().then(|| String::from_utf8_lossy(&r.stdout).trim().to_owned())
}

fn existe(programa: &str) -> bool {
    std::env::var_os("PATH").is_some_and(|p| std::env::split_paths(&p).any(|d| d.join(programa).is_file()))
}

/// «'file:///a%20b.jpg'» → «/a b.jpg»
fn ruta_de(valor: &str) -> Option<PathBuf> {
    let v = valor.trim().trim_matches('\'');
    let v = v.strip_prefix("file://").unwrap_or(v);
    if !v.starts_with('/') {
        return None;
    }
    let b = v.as_bytes();
    let mut r = Vec::with_capacity(b.len());
    let mut i = 0;
    while i < b.len() {
        let hex = (b[i] == b'%').then(|| b.get(i + 1..i + 3)).flatten().and_then(|h| u8::from_str_radix(std::str::from_utf8(h).ok()?, 16).ok());
        r.push(hex.unwrap_or(b[i]));
        i += if hex.is_some() { 3 } else { 1 };
    }
    Some(PathBuf::from(String::from_utf8(r).ok()?))
}

/// La última línea «Image=» de los ajustes de Plasma.
fn imagen_plasma(texto: &str) -> Option<PathBuf> {
    texto.lines().rev().filter_map(|l| l.strip_prefix("Image=")).find_map(ruta_de)
}

impl Escritorio {
    pub fn detectar() -> Option<Self> {
        let e = std::env::var("XDG_CURRENT_DESKTOP").unwrap_or_default().to_uppercase();
        let es = |n: &str| e.split(':').any(|p| p.contains(n));
        if es("KDE") && existe("plasma-apply-wallpaperimage") {
            return Some(Self::Plasma);
        }
        if es("XFCE") && existe("xfconf-query") {
            let p = salida("xfconf-query", &["-c", "xfce4-desktop", "-l"])?;
            return Some(Self::Xfce(p.lines().filter(|l| l.ends_with("/last-image")).map(str::to_owned).collect()));
        }
        if es("CINNAMON") {
            return Some(Self::Gsettings("org.cinnamon.desktop.background", &["picture-uri"]));
        }
        if es("MATE") {
            return Some(Self::Gsettings("org.mate.background", &["picture-filename"]));
        }
        if ["GNOME", "UNITY", "BUDGIE", "PANTHEON"].iter().any(|n| es(n)) {
            return Some(Self::Gsettings("org.gnome.desktop.background", &["picture-uri", "picture-uri-dark"]));
        }
        if std::env::var_os("WAYLAND_DISPLAY").is_some() {
            return existe("swaybg").then_some(Self::Swaybg);
        }
        (std::env::var_os("DISPLAY").is_some() && existe("feh")).then_some(Self::Feh)
    }

    /// Lo que hay puesto ahora, una línea por ajuste, para poder devolverlo igual.
    fn leer(&self) -> Vec<String> {
        match self {
            Self::Gsettings(esquema, claves) => claves.iter().map(|k| salida("gsettings", &["get", esquema, k]).unwrap_or_default()).collect(),
            Self::Xfce(p) => p.iter().map(|p| salida("xfconf-query", &["-c", "xfce4-desktop", "-p", p]).unwrap_or_default()).collect(),
            Self::Plasma => {
                let base = std::env::var_os("XDG_CONFIG_HOME").map(PathBuf::from);
                let base = base.unwrap_or_else(|| PathBuf::from(std::env::var_os("HOME").unwrap_or_default()).join(".config"));
                let t = std::fs::read_to_string(base.join("plasma-org.kde.plasma.desktop-appletsrc")).unwrap_or_default();
                imagen_plasma(&t).map(|p| p.to_string_lossy().into_owned()).into_iter().collect()
            }
            Self::Swaybg | Self::Feh => Vec::new(),
        }
    }

    fn guardado() -> PathBuf {
        datos().join("fondo-tuyo")
    }

    /// Se apunta tu fondo, salvo que lo que haya puesto sea nuestro (si el reloj se cerró de golpe).
    pub fn recordar(&self) {
        let ahora = self.leer();
        let nuestro = datos().to_string_lossy().into_owned();
        if !ahora.is_empty() && !ahora.iter().any(|v| ruta_de(v).is_some_and(|p| p.starts_with(&nuestro))) {
            let _ = std::fs::write(Self::guardado(), ahora.join("\n"));
        }
    }

    /// Tu imagen de siempre.
    pub fn original(&self) -> Option<PathBuf> {
        let nuestro = datos();
        let ahora = self.leer().iter().find_map(|v| ruta_de(v)).filter(|p| !p.starts_with(&nuestro));
        let p = ahora.or_else(|| std::fs::read_to_string(Self::guardado()).ok()?.lines().find_map(ruta_de))?;
        // Los fondos de Plasma son a veces una carpeta con varios tamaños.
        if p.is_dir() {
            let mut v: Vec<_> = std::fs::read_dir(p.join("contents/images")).ok()?.flatten().map(|e| e.path()).collect();
            v.sort_by_key(|p| std::fs::metadata(p).map_or(0, |m| m.len()));
            return v.pop();
        }
        Some(p)
    }

    pub fn poner(&self, imagen: &Path) {
        let i = imagen.to_string_lossy();
        match self {
            Self::Gsettings(esquema, claves) => {
                let v = if claves[0] == "picture-filename" { i.into_owned() } else { format!("file://{i}") };
                for k in *claves {
                    salida("gsettings", &["set", esquema, k, &v]);
                }
            }
            Self::Plasma => {
                salida("plasma-apply-wallpaperimage", &[&i]);
            }
            Self::Xfce(p) => {
                for p in p {
                    salida("xfconf-query", &["-c", "xfce4-desktop", "-p", p, "-s", &i]);
                }
            }
            Self::Swaybg => {
                // El nuevo se pone encima y luego se quita el anterior, para que no parpadee.
                static ANTERIOR: std::sync::Mutex<Option<std::process::Child>> = std::sync::Mutex::new(None);
                let nuevo = Command::new("swaybg").args(["-m", "fill", "-i", &i]).stderr(Stdio::null()).spawn().ok();
                std::thread::sleep(std::time::Duration::from_millis(700));
                if let Some(mut p) = std::mem::replace(&mut *ANTERIOR.lock().unwrap(), nuevo) {
                    let _ = p.kill();
                    let _ = p.wait();
                }
            }
            Self::Feh => {
                salida("feh", &["--no-fehbg", "--bg-fill", &i]);
            }
        }
    }

    pub fn devolver(&self) {
        let Ok(t) = std::fs::read_to_string(Self::guardado()) else { return };
        let v: Vec<&str> = t.lines().collect();
        match self {
            Self::Gsettings(esquema, claves) => {
                for (k, v) in claves.iter().zip(v).filter(|p| !p.1.is_empty()) {
                    salida("gsettings", &["set", esquema, k, v]);
                }
            }
            Self::Plasma => {
                if let Some(v) = v.first() {
                    salida("plasma-apply-wallpaperimage", &[v]);
                }
            }
            Self::Xfce(p) => {
                for (p, v) in p.iter().zip(v).filter(|p| !p.1.is_empty()) {
                    salida("xfconf-query", &["-c", "xfce4-desktop", "-p", p, "-s", v]);
                }
            }
            Self::Swaybg | Self::Feh => {}
        }
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn rutas_de_los_escritorios() {
        assert_eq!(ruta_de("'file:///home/yo/Im%C3%A1genes/a%20b.jpg'"), Some("/home/yo/Imágenes/a b.jpg".into()));
        assert_eq!(ruta_de("/a/100%.png"), Some("/a/100%.png".into()));
        assert_eq!(ruta_de("''"), None);
        let t = "[Containments][1]\nImage=file:///uno.png\n[Containments][2]\nImage=/dos.png\nOtra=x\n";
        assert_eq!(imagen_plasma(t), Some("/dos.png".into()));
    }
}
