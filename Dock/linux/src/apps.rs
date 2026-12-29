//! Las apps instaladas (archivos .desktop) y sus iconos.

use std::collections::{HashMap, HashSet};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};

#[derive(Clone, Default, Debug, PartialEq)]
pub struct App {
    /// Nombre del archivo sin «.desktop».
    pub id: String,
    pub nombre: String,
    pub orden: String,
    pub icono: String,
    pub clase: String,
    pub terminal: bool,
    pub visible: bool,
    /// Con qué más se la puede buscar, además de su nombre.
    pub para: Vec<String>,
    /// Lo que ofrece hacer dentro («Nueva ventana privada»): nombre y orden.
    pub acciones: Vec<(String, String)>,
    /// Un panel de la configuración del escritorio: no sale en la lista de apps, pero se encuentra al buscar.
    pub ajuste: bool,
    /// Los escritorios para los que es (OnlyShowIn).
    pub solo_en: String,
}

/// Lee la sección principal de un .desktop, con el nombre en español si lo tiene.
pub fn leer(id: &str, texto: &str) -> Option<App> {
    let mut a = App { id: id.into(), visible: true, ..Default::default() };
    let mut dentro = false;
    let mut en_espanol = false;
    let (mut generico, mut claves, mut categorias) = ([const { String::new() }; 2], [const { String::new() }; 2], String::new());
    // La acción que se está leyendo: nombre, si está en español, y orden.
    let mut accion: Option<(String, bool, String)> = None;
    for l in texto.lines().map(str::trim) {
        if l.starts_with('[') {
            dentro = l == "[Desktop Entry]";
            a.guardar_accion(accion.take());
            accion = l.starts_with("[Desktop Action ").then(Default::default);
            continue;
        }
        if let (Some(x), Some((k, v))) = (&mut accion, l.split_once('=')) {
            match k.trim() {
                "Name[es]" => (x.0, x.1) = (v.trim().into(), true),
                "Name" if !x.1 => x.0 = v.trim().into(),
                "Exec" => x.2 = v.trim().into(),
                _ => {}
            }
        }
        let Some((k, v)) = l.split_once('=').filter(|_| dentro) else { continue };
        let v = v.trim();
        match k.trim() {
            "Type" if v != "Application" => return None,
            "Hidden" if v == "true" => return None,
            "NoDisplay" if v == "true" => a.visible = false,
            "Name[es]" => (a.nombre, en_espanol) = (v.into(), true),
            "Name" if !en_espanol => a.nombre = v.into(),
            "Exec" => a.orden = v.into(),
            "Icon" => a.icono = v.into(),
            "StartupWMClass" => a.clase = v.to_lowercase(),
            "Terminal" => a.terminal = v == "true",
            "GenericName" => generico[0] = v.into(),
            "GenericName[es]" => generico[1] = v.into(),
            "Keywords" | "X-KDE-Keywords" => claves[0] = v.into(),
            "Keywords[es]" | "X-KDE-Keywords[es]" => claves[1] = v.into(),
            "Categories" => categorias = v.into(),
            "OnlyShowIn" => a.solo_en = v.into(),
            _ => {}
        }
    }
    a.guardar_accion(accion);
    let panel = ["gnome-control-center", "systemsettings", "kcmshell", "cinnamon-settings", "mate-", "xfce4-"].iter().any(|p| a.orden.rsplit('/').next().unwrap_or_default().starts_with(p));
    a.ajuste = !a.visible && (panel || categorias.split(';').any(|c| c == "Settings" || c == "X-GNOME-Settings-Panel"));
    a.para = crate::buscar::para_que(&a.nombre, &categorias, &[generico, claves].concat().join(" "));
    (!a.nombre.is_empty() && !a.orden.is_empty()).then_some(a)
}

/// Carpetas de datos, de más a menos importante.
fn carpetas() -> Vec<PathBuf> {
    let casa = PathBuf::from(std::env::var_os("HOME").unwrap_or_default());
    let mia = std::env::var_os("XDG_DATA_HOME").map_or_else(|| casa.join(".local/share"), PathBuf::from);
    let resto = std::env::var("XDG_DATA_DIRS").ok().filter(|v| !v.is_empty()).unwrap_or_else(|| "/usr/local/share:/usr/share".into());
    let mut v = vec![mia, casa.join(".local/share/flatpak/exports/share")];
    v.extend(resto.split(':').map(PathBuf::from));
    v.extend(["/var/lib/flatpak/exports/share", "/var/lib/snapd/desktop"].map(PathBuf::from));
    let mut vistas = HashSet::new();
    v.retain(|p| vistas.insert(p.clone()));
    v
}

fn buscar(dir: &Path, prefijo: &str, hondo: u8, lista: &mut HashMap<String, Option<App>>) {
    for e in std::fs::read_dir(dir).into_iter().flatten().flatten() {
        let (p, nombre) = (e.path(), e.file_name().to_string_lossy().into_owned());
        if p.is_dir() && hondo > 0 {
            buscar(&p, &format!("{prefijo}{nombre}-"), hondo - 1, lista);
        } else if let Some(id) = nombre.strip_suffix(".desktop") {
            let id = format!("{prefijo}{id}");
            // El primero manda: un .desktop del usuario tapa al del sistema, aunque sea para esconderlo.
            lista.entry(id).or_insert_with_key(|id| std::fs::read_to_string(&p).ok().and_then(|t| leer(id, &t)));
        }
    }
}

/// Todas, por orden alfabético.
pub fn instaladas() -> Vec<App> {
    let mut m = HashMap::new();
    for c in carpetas() {
        buscar(&c.join("applications"), "", 2, &mut m);
    }
    let mut v: Vec<App> = m.into_values().flatten().collect();
    let escritorio = std::env::var("XDG_CURRENT_DESKTOP").unwrap_or_default();
    for a in v.iter_mut().filter(|a| a.ajuste) {
        let suyo = a.solo_en.is_empty() || a.solo_en.split(';').any(|s| !s.is_empty() && escritorio.split(':').any(|e| e == s));
        a.ajuste = suyo && argumentos(&a.orden).first().is_some_and(|p| Path::new(p).is_absolute() && Path::new(p).is_file() || existe(p));
    }
    v.sort_by_cached_key(|a| simple(&a.nombre));
    v
}

/// Minúsculas y sin acentos, para buscar y ordenar.
pub fn simple(t: &str) -> String {
    t.to_lowercase()
        .chars()
        .map(|c| match c {
            'á' | 'à' | 'ä' | 'â' => 'a',
            'é' | 'è' | 'ë' | 'ê' => 'e',
            'í' | 'ì' | 'ï' | 'î' => 'i',
            'ó' | 'ò' | 'ö' | 'ô' => 'o',
            'ú' | 'ù' | 'ü' | 'û' => 'u',
            'ñ' => 'n',
            c => c,
        })
        .collect()
}

/// Las palabras de Exec, sin los huecos para archivos (%f, %U...).
pub fn argumentos(orden: &str) -> Vec<String> {
    let mut v = Vec::new();
    let mut p = String::new();
    let (mut comillas, mut hay) = (false, false);
    let mut c = orden.chars();
    while let Some(x) = c.next() {
        match x {
            '"' => (comillas, hay) = (!comillas, true),
            '\\' if comillas => p.extend(c.next()),
            '%' if !comillas => {
                if c.next() == Some('%') {
                    p.push('%');
                }
            }
            ' ' if !comillas => {
                if hay || !p.is_empty() {
                    v.push(std::mem::take(&mut p));
                }
                hay = false;
            }
            x => p.push(x),
        }
    }
    if hay || !p.is_empty() {
        v.push(p);
    }
    v
}

pub fn existe(programa: &str) -> bool {
    std::env::var_os("PATH").is_some_and(|p| std::env::split_paths(&p).any(|d| d.join(programa).is_file()))
}

impl App {
    fn guardar_accion(&mut self, a: Option<(String, bool, String)>) {
        if let Some((nombre, _, orden)) = a.filter(|a| !a.0.is_empty() && !a.2.is_empty()) {
            self.acciones.push((nombre, orden));
        }
    }

    pub fn abrir(&self) {
        lanzar(&self.con_orden(&self.orden));
    }

    /// El programa y sus argumentos para esa orden suya, con la terminal delante si la necesita.
    pub fn con_orden(&self, orden: &str) -> Vec<String> {
        let mut a = argumentos(orden);
        if self.terminal {
            let t = ["x-terminal-emulator", "konsole", "gnome-terminal", "xfce4-terminal", "alacritty", "kitty", "xterm"];
            let Some(t) = t.into_iter().find(|t| existe(t)) else { return vec![] };
            a.splice(0..0, [t.to_owned(), if t == "gnome-terminal" { "--".into() } else { "-e".into() }]);
        }
        a
    }

    /// ¿Es de esta app una ventana con esa clase de X11?
    pub fn es_suya(&self, clases: &[String]) -> bool {
        let id = self.id.to_lowercase();
        let corto = id.rsplit('.').next().unwrap_or(&id);
        let exe = argumentos(&self.orden).first().map(|p| p.rsplit('/').next().unwrap_or(p).to_lowercase()).unwrap_or_default();
        clases.iter().any(|c| if self.clase.is_empty() { *c == id || c == corto || *c == exe } else { *c == self.clase || *c == id })
    }
}

/// En su propia sesión: si se cierra el Dock, la app sigue.
pub fn lanzar(a: &[String]) {
    use std::os::unix::process::CommandExt;
    let Some((programa, resto)) = a.split_first() else { return };
    let mut c = Command::new(programa);
    c.args(resto).stdin(Stdio::null()).stdout(Stdio::null()).stderr(Stdio::null());
    if let Some(h) = std::env::var_os("HOME") {
        c.current_dir(h);
    }
    // SAFETY: setsid no reserva memoria ni toca nada compartido con el proceso padre.
    unsafe {
        c.pre_exec(|| {
            libc::setsid();
            Ok(())
        });
    }
    if let Ok(mut h) = c.spawn() {
        // Hay que recoger el proceso cuando termine, o se quedaría como zombi.
        std::thread::spawn(move || h.wait());
    }
}

// ---------- Iconos ----------

pub struct Iconos {
    temas: Vec<String>,
    bases: Vec<PathBuf>,
}

/// El tamaño por el que empieza una carpeta: «48x48» → 48, «scalable» → el mejor.
fn tamano_de(carpeta: &str) -> Option<u32> {
    if carpeta == "scalable" {
        return Some(u32::MAX);
    }
    if carpeta.contains("@") {
        return None;
    }
    carpeta.split('x').next()?.parse().ok()
}

impl Iconos {
    pub fn nuevo() -> Self {
        let bases: Vec<PathBuf> = carpetas().into_iter().map(|c| c.join("icons")).filter(|c| c.is_dir()).collect();
        let mut temas = Vec::new();
        let mut pendientes: Vec<String> = tema_actual().into_iter().collect();
        while let Some(t) = pendientes.pop() {
            if temas.contains(&t) || temas.len() > 12 {
                continue;
            }
            // Los temas de los que hereda se miran después.
            if let Some(i) = bases.iter().find_map(|b| std::fs::read_to_string(b.join(&t).join("index.theme")).ok()) {
                let padres = i.lines().find_map(|l| l.strip_prefix("Inherits=")).unwrap_or_default();
                pendientes.extend(padres.split(',').rev().map(|p| p.trim().to_owned()));
            }
            temas.push(t);
        }
        for t in ["hicolor", "Adwaita", "breeze"] {
            if !temas.iter().any(|x| x == t) {
                temas.push(t.into());
            }
        }
        Self { temas, bases }
    }

    pub fn archivo(&self, icono: &str) -> Option<PathBuf> {
        if icono.starts_with('/') {
            return Some(PathBuf::from(icono)).filter(|p| p.is_file());
        }
        // Algunas apps ponen la extensión aunque no toca.
        let icono = icono.strip_suffix(".png").or(icono.strip_suffix(".svg")).unwrap_or(icono);
        if icono.is_empty() || icono.contains('/') {
            return None;
        }
        for t in &self.temas {
            let mut mejor: Option<(u32, PathBuf)> = None;
            for b in &self.bases {
                for d in std::fs::read_dir(b.join(t)).into_iter().flatten().flatten() {
                    let n = d.file_name().to_string_lossy().into_owned();
                    // Hay dos formas: «48x48/apps/x.png» (hicolor) y «apps/48/x.svg» (breeze).
                    let mut mirar = |medida: u32, dir: PathBuf| {
                        for ext in ["svg", "png"] {
                            let p = dir.join(format!("{icono}.{ext}"));
                            if mejor.as_ref().is_none_or(|m| medida > m.0) && p.is_file() {
                                mejor = Some((medida, p));
                            }
                        }
                    };
                    if let Some(m) = tamano_de(&n) {
                        for clase in ["apps", "places", "devices"] {
                            mirar(m, d.path().join(clase));
                        }
                    } else if ["apps", "places"].contains(&n.as_str()) {
                        for e in std::fs::read_dir(d.path()).into_iter().flatten().flatten() {
                            if let Some(m) = tamano_de(&e.file_name().to_string_lossy()) {
                                mirar(m, e.path());
                            }
                        }
                    }
                }
            }
            if let Some(m) = mejor {
                return Some(m.1);
            }
        }
        ["/usr/share/pixmaps", "/usr/local/share/pixmaps"]
            .iter()
            .flat_map(|d| ["png", "svg"].map(|e| PathBuf::from(format!("{d}/{icono}.{e}"))))
            .find(|p| p.is_file())
    }
}

fn tema_actual() -> Option<String> {
    let casa = PathBuf::from(std::env::var_os("HOME")?);
    let t = std::fs::read_to_string(casa.join(".config/kdeglobals")).unwrap_or_default();
    let kde = t.split("[Icons]").nth(1).and_then(|s| s.lines().skip(1).take_while(|l| !l.starts_with('[')).find_map(|l| l.strip_prefix("Theme=")));
    if let Some(t) = kde {
        return Some(t.to_owned());
    }
    let r = Command::new("gsettings").args(["get", "org.gnome.desktop.interface", "icon-theme"]).stderr(Stdio::null()).output().ok()?;
    let t = String::from_utf8_lossy(&r.stdout).trim().trim_matches('\'').to_owned();
    (!t.is_empty()).then_some(t)
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn lee_un_desktop() {
        let t = "[Desktop Entry]\nType=Application\nName=Files\nName[es]=Archivos\nName[fr]=Fichiers\nExec=nautilus --new-window %U\nIcon=org.gnome.Nautilus\nStartupWMClass=Org.gnome.Nautilus\n[Desktop Action x]\nName=Otra\nExec=no\n";
        let a = leer("org.gnome.Nautilus", t).unwrap();
        assert_eq!((a.nombre.as_str(), a.orden.as_str()), ("Archivos", "nautilus --new-window %U"));
        assert!(a.visible && a.es_suya(&["org.gnome.nautilus".into()]) && !a.es_suya(&["firefox".into()]));
        assert_eq!(leer("x", "[Desktop Entry]\nType=Link\nName=a\nExec=b"), None);
        assert!(!leer("x", "[Desktop Entry]\nName=a\nExec=b\nNoDisplay=true").unwrap().visible);
    }

    #[test]
    fn ventanas_sin_clase_declarada() {
        let a = leer("org.kde.dolphin", "[Desktop Entry]\nName=Dolphin\nExec=/usr/bin/dolphin %u").unwrap();
        assert!(a.es_suya(&["dolphin".into()]));
    }

    #[test]
    fn orden_con_comillas() {
        assert_eq!(argumentos(r#""/opt/Mi App/app" --url %u "a \"b\"" 100%%"#), ["/opt/Mi App/app", "--url", "a \"b\"", "100%"]);
    }
}
