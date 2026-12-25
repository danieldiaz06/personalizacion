//! Ajustes en `~/.config/reloj/reloj.conf`, una línea `clave = valor` por ajuste.

use std::path::{Path, PathBuf};
use std::time::SystemTime;

#[derive(Clone, PartialEq, Debug)]
pub struct Ajustes {
    /// Vacío: el fondo que tenga puesto el escritorio.
    pub fondo: String,
    /// La misma imagen solo con el sujeto. Vacío: nada delante.
    pub recorte: String,
    /// La imagen de la que se hizo el recorte: si cambia, ya no encaja.
    pub recorte_de: String,
    pub posicion: f32,
    pub tamano: f32,
    pub grosor: String,
    pub color: String,
    pub fecha_visible: bool,
    pub pantalla: Option<(u32, u32)>,
}

impl Default for Ajustes {
    fn default() -> Self {
        Self {
            fondo: String::new(),
            recorte: String::new(),
            recorte_de: String::new(),
            posicion: 0.36,
            tamano: 0.30,
            grosor: "normal".into(),
            color: "auto".into(),
            fecha_visible: true,
            pantalla: None,
        }
    }
}

fn base(variable: &str, si_no: &str) -> PathBuf {
    std::env::var_os(variable)
        .map(PathBuf::from)
        .unwrap_or_else(|| PathBuf::from(std::env::var_os("HOME").unwrap_or_default()).join(si_no))
        .join("reloj")
}

pub fn carpeta() -> PathBuf {
    base("XDG_CONFIG_HOME", ".config")
}

/// Las imágenes que dibuja y el fondo que había antes.
pub fn datos() -> PathBuf {
    let d = base("XDG_DATA_HOME", ".local/share");
    let _ = std::fs::create_dir_all(&d);
    d
}

const POSICIONES: [(&str, f32); 4] = [("arriba", 0.26), ("detras", 0.36), ("centro", 0.5), ("abajo", 0.72)];
const TAMANOS: [(&str, f32); 3] = [("mediano", 0.2), ("grande", 0.3), ("enorme", 0.4)];

fn de_lista(lista: &[(&str, f32)], valor: &str) -> Result<f32, String> {
    if let Some(v) = lista.iter().find(|p| p.0 == valor) {
        return Ok(v.1);
    }
    // También vale un tanto por uno, como en el archivo.
    let opciones: Vec<_> = lista.iter().map(|p| p.0).collect();
    valor.parse().ok().filter(|v| (0.05..=0.95).contains(v)).ok_or(format!("Elige entre: {}", opciones.join(", ")))
}

fn una_de(opciones: &[&str], valor: &str) -> Result<String, String> {
    if opciones.contains(&valor) { Ok(valor.into()) } else { Err(format!("Elige entre: {}", opciones.join(", "))) }
}

fn imagen(valor: &str) -> Result<String, String> {
    let p = std::fs::canonicalize(valor).map_err(|_| format!("No encuentro {valor}"))?;
    Ok(p.to_string_lossy().into_owned())
}

impl Ajustes {
    fn ruta() -> PathBuf {
        carpeta().join("reloj.conf")
    }

    pub fn fecha() -> Option<SystemTime> {
        std::fs::metadata(Self::ruta()).ok()?.modified().ok()
    }

    pub fn cargar() -> Self {
        Self::leer(&std::fs::read_to_string(Self::ruta()).unwrap_or_default())
    }

    fn leer(texto: &str) -> Self {
        let mut a = Self::default();
        for l in texto.lines() {
            let Some((k, v)) = l.split_once('=') else { continue };
            let v = v.trim();
            match k.trim() {
                "fondo" => a.fondo = v.into(),
                "recorte" => a.recorte = v.into(),
                "recorte_de" => a.recorte_de = v.into(),
                // Un valor que no se entiende deja el de serie.
                otra => {
                    let _ = a.cambiar(otra, v);
                }
            }
        }
        a
    }

    fn escribir(&self) -> String {
        let pantalla = self.pantalla.map_or("auto".into(), |(w, h)| format!("{w}x{h}"));
        format!(
            "fondo = {}\nrecorte = {}\nrecorte_de = {}\nposicion = {}\ntamano = {}\ngrosor = {}\ncolor = {}\nfecha = {}\npantalla = {pantalla}\n",
            self.fondo,
            self.recorte,
            self.recorte_de,
            self.posicion,
            self.tamano,
            self.grosor,
            self.color,
            if self.fecha_visible { "si" } else { "no" },
        )
    }

    pub fn guardar(&self) -> std::io::Result<()> {
        std::fs::create_dir_all(carpeta())?;
        let nuevo = Self::ruta().with_extension("nuevo");
        std::fs::write(&nuevo, self.escribir())?;
        std::fs::rename(nuevo, Self::ruta())
    }

    pub fn cambiar(&mut self, clave: &str, valor: &str) -> Result<(), String> {
        match clave {
            "fondo" => self.fondo = if valor == "sistema" { String::new() } else { imagen(valor)? },
            "recorte" if valor == "no" => (self.recorte, self.recorte_de) = Default::default(),
            "recorte" => {
                self.recorte = imagen(valor)?;
                self.recorte_de = self.fondo.clone();
            }
            "posicion" => self.posicion = de_lista(&POSICIONES, valor)?,
            "tamano" | "tamaño" => self.tamano = de_lista(&TAMANOS, valor)?,
            "grosor" => self.grosor = una_de(&["fina", "normal", "gruesa"], valor)?,
            "color" => self.color = una_de(&["auto", "blanco", "negro"], valor)?,
            "fecha" => self.fecha_visible = una_de(&["si", "no"], &valor.replace('í', "i"))? == "si",
            "pantalla" if valor == "auto" => self.pantalla = None,
            "pantalla" => {
                let medida = valor.split_once('x').and_then(|(w, h)| Some((w.parse().ok()?, h.parse().ok()?)));
                let valida = medida.filter(|(w, h)| (320..=16384).contains(w) && (240..=16384).contains(h));
                self.pantalla = Some(valida.ok_or("Escríbela así: 1920x1080")?);
            }
            _ => return Err(format!("No existe la opción «{clave}». Con «reloj ayuda» salen todas.")),
        }
        Ok(())
    }

    /// El recorte, solo si se hizo de la imagen en uso.
    pub fn recorte_activo(&self) -> Option<&Path> {
        (!self.recorte.is_empty() && self.recorte_de == self.fondo).then(|| Path::new(&self.recorte))
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn se_guarda_y_se_lee_igual() {
        let mut a = Ajustes { fondo: "/a b/c=d.jpg".into(), ..Default::default() };
        for (k, v) in [("posicion", "abajo"), ("tamano", "enorme"), ("grosor", "fina"), ("color", "negro"), ("fecha", "no"), ("pantalla", "2560x1440")] {
            a.cambiar(k, v).unwrap();
        }
        assert_eq!(Ajustes::leer(&a.escribir()), a);
        assert_eq!(Ajustes::leer("color = verde\nbasura\nposicion = nan"), Ajustes::default());
        assert!(a.cambiar("tamano", "gigante").is_err());
    }

    #[test]
    fn el_recorte_no_vale_con_otra_imagen() {
        let mut a = Ajustes { fondo: "x".into(), recorte: "r".into(), recorte_de: "x".into(), ..Default::default() };
        assert!(a.recorte_activo().is_some());
        a.fondo = "y".into();
        assert!(a.recorte_activo().is_none());
    }
}
