//! Ajustes y apps del Dock, en `~/.config/dock/dock.conf`.

use crate::apps::App;
use std::path::PathBuf;

#[derive(Clone, PartialEq, Debug)]
pub struct Ajustes {
    /// Alto de los iconos, en puntos.
    pub tamano: f32,
    /// Cuánto crece el icono bajo el ratón; 1 = nada.
    pub ampliacion: f32,
    /// Se esconde y sale al llevar el ratón abajo.
    pub ocultar: bool,
    pub apps: Vec<String>,
}

fn ruta() -> PathBuf {
    std::env::var_os("XDG_CONFIG_HOME")
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(std::env::var_os("HOME").unwrap_or_default()).join(".config"))
        .join("dock/dock.conf")
}

/// La primera vez: navegador, archivos, correo, música, ajustes y terminal, de lo que haya instalado.
fn de_serie(instaladas: &[App]) -> Vec<String> {
    const GRUPOS: [&[&str]; 7] = [
        &["org.gnome.Nautilus", "org.kde.dolphin", "nemo", "thunar", "caja", "pcmanfm"],
        &["firefox", "org.mozilla.firefox", "google-chrome", "chromium", "brave-browser", "org.gnome.Epiphany"],
        &["org.gnome.Geary", "thunderbird", "org.mozilla.Thunderbird"],
        &["code", "com.visualstudio.code", "org.gnome.TextEditor", "org.kde.kate"],
        &["spotify", "com.spotify.Client"],
        &["steam", "com.valvesoftware.Steam"],
        &["org.gnome.Terminal", "org.gnome.Ptyxis", "org.gnome.Console", "org.kde.konsole", "xfce4-terminal", "alacritty", "kitty"],
    ];
    GRUPOS.iter().filter_map(|g| g.iter().find(|id| instaladas.iter().any(|a| a.id == **id))).map(|s| s.to_string()).collect()
}

impl Ajustes {
    fn nuevos() -> Self {
        Self { tamano: 48.0, ampliacion: 1.45, ocultar: false, apps: Vec::new() }
    }

    pub fn cargar(instaladas: &[App]) -> Self {
        match std::fs::read_to_string(ruta()) {
            Ok(t) => Self::leer(&t),
            Err(_) => Self { apps: de_serie(instaladas), ..Self::nuevos() },
        }
    }

    fn leer(t: &str) -> Self {
        let mut a = Self::nuevos();
        let numero = |v: &str, min: f32, max: f32| v.parse::<f32>().ok().filter(|n| n.is_finite()).map(|n| n.clamp(min, max));
        for (k, v) in t.lines().filter_map(|l| l.split_once('=')) {
            let v = v.trim();
            match k.trim() {
                "tamano" => a.tamano = numero(v, 32.0, 96.0).unwrap_or(a.tamano),
                "ampliacion" => a.ampliacion = numero(v, 1.0, 2.0).unwrap_or(a.ampliacion),
                "ocultar" => a.ocultar = v == "si",
                "app" if !v.is_empty() => a.apps.push(v.into()),
                _ => {}
            }
        }
        a
    }

    fn escribir(&self) -> String {
        let mut t = format!("tamano = {}\nampliacion = {}\nocultar = {}\n", self.tamano, self.ampliacion, if self.ocultar { "si" } else { "no" });
        for a in &self.apps {
            t += &format!("app = {a}\n");
        }
        t
    }

    pub fn guardar(&self) {
        let r = ruta();
        let nuevo = r.with_extension("nuevo");
        let _ = std::fs::create_dir_all(r.parent().unwrap()).and_then(|_| std::fs::write(&nuevo, self.escribir())).and_then(|_| std::fs::rename(&nuevo, &r));
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn se_guardan_y_se_leen_igual() {
        let a = Ajustes { tamano: 56.0, ampliacion: 1.0, ocultar: true, apps: vec!["b".into(), "a".into()] };
        assert_eq!(Ajustes::leer(&a.escribir()), a);
        assert_eq!(Ajustes::leer("tamano = 9999\nampliacion = NaN").tamano, 96.0);
    }
}
