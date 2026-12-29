//! Lo que encuentra el menú: las apps por su nombre o por lo que hacen, sus acciones, los ajustes del escritorio y los archivos.
//! Todo sale de este equipo y nada sale de él.

use crate::apps::{App, simple};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};
use std::time::{Duration, Instant, SystemTime};

#[derive(Clone, Copy, PartialEq, Debug)]
pub enum Dibujo {
    /// El icono de esa app de la lista.
    App(usize),
    Carpeta,
    Archivo,
    Lupa,
}

#[derive(Clone, PartialEq, Debug)]
pub enum Cosa {
    App(usize),
    /// Un resultado en una línea, con la orden que lo abre. `archivo`: para enseñarlo en su carpeta.
    Fila { texto: String, donde: String, dibujo: Dibujo, orden: Vec<String>, archivo: Option<PathBuf> },
}

pub struct Seccion {
    pub titulo: &'static str,
    pub cosas: Vec<Cosa>,
}

// ---------- Texto ----------

fn texto(t: &str) -> String {
    simple(t).replace("wi-fi", "wifi")
}

fn palabras(t: &str) -> Vec<&str> {
    t.split(|c: char| !c.is_alphanumeric()).filter(|p| !p.is_empty()).collect()
}

/// Las palabras de lo buscado que dicen algo: «fondo de pantalla» → fondo, pantalla.
fn pedidas(t: &str) -> Vec<&str> {
    const VACIAS: &[&str] = &["a", "al", "con", "de", "del", "el", "en", "la", "las", "lo", "los", "mi", "mis", "para", "por", "un", "una", "y", "the", "of", "to"];
    let todas = palabras(t);
    let utiles: Vec<&str> = todas.iter().copied().filter(|p| !VACIAS.contains(p)).collect();
    if utiles.is_empty() { todas } else { utiles }
}

fn todas_en(pedidas: &[&str], en: &[&str]) -> bool {
    !pedidas.is_empty() && pedidas.iter().all(|p| en.iter().any(|e| e.starts_with(p)))
}

/// La misma palabra con una errata, también si está a medias.
fn cerca(q: &str, palabra: &str) -> bool {
    let (q, p): (Vec<char>, Vec<char>) = (q.chars().collect(), palabra.chars().collect());
    if q.len() < 4 || p.len() < 3 || (q[0] != p[0] && !(q[0] == p[1] && q[1] == p[0])) {
        return false;
    }
    (3.max(q.len() - 1)..=p.len().min(q.len() + 1)).any(|n| distancia(&q, &p[..n]) <= 1)
}

/// Letras que hay que poner, quitar, cambiar o intercambiar.
fn distancia(a: &[char], b: &[char]) -> usize {
    let mut d = vec![vec![0; b.len() + 1]; a.len() + 1];
    for i in 0..=a.len() {
        for j in 0..=b.len() {
            d[i][j] = if i == 0 || j == 0 {
                i + j
            } else {
                let mut m = (d[i - 1][j] + 1).min(d[i][j - 1] + 1).min(d[i - 1][j - 1] + usize::from(a[i - 1] != b[j - 1]));
                if i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1] {
                    m = m.min(d[i - 2][j - 2] + 1);
                }
                m
            };
        }
    }
    d[a.len()][b.len()]
}

// ---------- Para qué sirve cada app ----------

/// Categoría del .desktop → con qué se la puede buscar.
const CATEGORIAS: &[(&str, &str)] = &[
    ("WebBrowser", "navegador internet web paginas"),
    ("Email", "correo email mensajes"),
    ("Game", "juegos jugar"),
    ("Audio", "musica canciones sonido audio"),
    ("Music", "musica canciones"),
    ("Video", "video peliculas"),
    ("AudioVideoEditing", "editar video audio montaje"),
    ("Recorder", "grabar"),
    ("Graphics", "imagen imagenes fotos"),
    ("2DGraphics", "dibujar editar"),
    ("RasterGraphics", "dibujar editar"),
    ("Photography", "fotos camara"),
    ("Scanning", "escanear escaner"),
    ("Office", "oficina documentos"),
    ("WordProcessor", "documento texto escribir word docx"),
    ("Spreadsheet", "hoja calculo tabla excel xlsx"),
    ("Presentation", "presentacion diapositivas powerpoint pptx"),
    ("Calculator", "calculadora cuentas sumar"),
    ("Calendar", "calendario agenda eventos"),
    ("TextEditor", "texto editor notas txt"),
    ("Development", "programar codigo desarrollo"),
    ("IDE", "editor programar codigo"),
    ("TerminalEmulator", "terminal consola comandos shell"),
    ("FileManager", "archivos carpetas explorador"),
    ("FileTransfer", "descargar descargas ftp"),
    ("P2P", "descargar descargas torrent"),
    ("InstantMessaging", "chat mensajes"),
    ("Chat", "chat mensajes"),
    ("VideoConference", "videollamada reuniones"),
    ("RemoteAccess", "remoto escritorio conectar"),
    ("Archiving", "comprimir descomprimir zip rar"),
    ("Printing", "imprimir impresora"),
    ("PackageManager", "instalar desinstalar programas tienda aplicaciones"),
    ("Monitor", "procesos rendimiento memoria cpu"),
    ("Settings", "ajustes configuracion preferencias"),
    ("Clock", "alarma temporizador hora"),
    ("Maps", "mapas direcciones"),
];

/// Apps conocidas que no lo cuentan bien en su .desktop (palabras enteras de su nombre).
const CONOCIDAS: &[(&str, &str)] = &[
    ("chrome|chromium|firefox|librewolf|brave|vivaldi|opera|tor browser", "navegador internet web"),
    ("steam|lutris|heroic|bottles|minecraft|prism launcher|retroarch", "juegos jugar lanzador"),
    ("discord|telegram|slack|teams|zoom|signal|whatsapp|element", "chat mensajes llamadas videollamada voz"),
    ("spotify", "musica canciones podcast"),
    ("vlc|mpv", "video musica peliculas"),
    ("obs studio|obs", "grabar pantalla directo streaming"),
    ("visual studio code|vscodium|zed|sublime text", "editor codigo programar"),
    ("obsidian|notas|joplin|notion", "notas apuntes escribir"),
    ("gimp|krita|inkscape|photopea", "dibujar editar imagen fotos photoshop"),
    ("kdenlive|shotcut|davinci resolve", "editar video montaje"),
    ("virtualbox|virt manager|docker desktop|vmware|boxes|cajas", "maquina virtual virtualizacion"),
    ("keepassxc|bitwarden", "contrasenas claves"),
    ("flameshot|spectacle|ksnip|captura de pantalla|screenshot", "captura pantallazo recortar"),
    ("calendario", "eventos agenda citas"),
    ("recordatorios", "tareas pendientes avisos"),
    ("reloj", "alarma temporizador cronometro hora"),
    ("claude|chatgpt", "ia inteligencia artificial chat asistente"),
];

/// Con qué más se puede encontrar una app: lo que dice su .desktop y las listas de arriba.
pub fn para_que(nombre: &str, categorias: &str, claves: &str) -> Vec<String> {
    let mut t = texto(claves);
    for (c, p) in CATEGORIAS {
        if categorias.split(';').any(|x| x == *c) {
            t += " ";
            t += p;
        }
    }
    let n = texto(nombre);
    let n = format!(" {} ", palabras(&n).join(" "));
    for (nombres, p) in CONOCIDAS {
        if nombres.split('|').any(|x| n.contains(&format!(" {x} "))) {
            t += " ";
            t += p;
        }
    }
    let mut v: Vec<String> = palabras(&t).into_iter().map(str::to_owned).collect();
    v.sort();
    v.dedup();
    v
}

// ---------- Qué tal encaja ----------

const POR_NOMBRE: u32 = 60;

/// 100, igual; 90, su principio; 80, sus palabras; 70, sus iniciales; 60, dentro; 40, por lo que hace. 0 es que no.
fn puntos(nombre: &str, para: &[String], b: &str, pedidas: &[&str]) -> u32 {
    let n = texto(nombre);
    let p = palabras(&n);
    let iniciales: String = p.iter().filter_map(|p| p.chars().next()).collect();
    let letras = b.chars().count();
    if n == b {
        100
    } else if n.starts_with(b) {
        90
    } else if todas_en(pedidas, &p) {
        80
    } else if letras >= 2 && iniciales.starts_with(b) {
        70
    } else if letras >= 3 && n.contains(b) {
        POR_NOMBRE
    } else if letras >= 3 && todas_en(pedidas, &p.into_iter().chain(para.iter().map(String::as_str)).collect::<Vec<_>>()) {
        40
    } else {
        0
    }
}

fn ordenar<T>(mut v: Vec<(u32, usize, T)>) -> Vec<(u32, usize, T)> {
    v.sort_by_key(|(s, largo, _)| (std::cmp::Reverse(*s), *largo));
    v
}

/// Todo lo que hay para esa búsqueda. `columnas`: las apps que caben en una fila.
pub fn resultados(apps: &[App], archivos: &[Archivo], busqueda: &str, columnas: usize) -> Vec<Seccion> {
    let b = texto(busqueda.trim());
    let pedidas = pedidas(&b);
    let todas = || apps.iter().enumerate();
    let mut suyas = ordenar(todas().filter(|(_, a)| a.visible).map(|(i, a)| (puntos(&a.nombre, &a.para, &b, &pedidas), a.nombre.len(), i)).filter(|x| x.0 > 0).collect());
    if suyas.is_empty() {
        // Quizá con una errata: «frefox».
        let hay = |a: &App| {
            let n = texto(&a.nombre);
            let p = palabras(&n);
            !pedidas.is_empty() && pedidas.iter().all(|q| p.iter().any(|p| cerca(q, p)))
        };
        suyas = todas().filter(|(_, a)| a.visible && hay(a)).map(|(i, a)| (30, a.nombre.len(), i)).take(columnas).collect();
    }
    // Las que solo tienen que ver con lo buscado, dos filas como mucho.
    let con_nombre = suyas.iter().filter(|x| x.0 >= POR_NOMBRE).count();
    suyas.truncate(con_nombre.max(columnas * 2));

    let fila = |texto: &str, donde: &str, i: usize, orden: Vec<String>| Cosa::Fila { texto: texto.into(), donde: donde.into(), dibujo: Dibujo::App(i), orden, archivo: None };
    let mut dentro = Vec::new();
    if b.chars().count() >= 3 {
        for (i, a) in todas().filter(|(_, a)| a.visible) {
            let n = texto(&a.nombre);
            let de: Vec<String> = palabras(&n).into_iter().map(str::to_owned).collect();
            for (nombre, orden) in &a.acciones {
                let s = puntos(nombre, &de, &b, &pedidas);
                if s > 0 {
                    dentro.push((s, nombre.len(), fila(nombre, &a.nombre, i, a.con_orden(orden))));
                }
            }
        }
    }
    let conf = todas().filter(|(_, a)| a.ajuste).map(|(i, a)| (puntos(&a.nombre, &a.para, &b, &pedidas), a.nombre.len(), fila(&a.nombre, "", i, a.con_orden(&a.orden))));
    let conf = ordenar(conf.filter(|x| x.0 > 0).collect());
    // «Bluetooth» es antes un ajuste que cualquier app que tenga algo que ver.
    let conf_antes = con_nombre == 0 && conf.first().is_some_and(|x| x.0 == 100);

    let cinco = |v: Vec<(u32, usize, Cosa)>| {
        let mut l: Vec<Cosa> = Vec::new();
        for (_, _, c) in v {
            if l.len() < 5 && !l.contains(&c) {
                l.push(c);
            }
        }
        l
    };
    let mut r = vec![
        Seccion { titulo: "Apps", cosas: suyas.into_iter().map(|x| Cosa::App(x.2)).collect() },
        Seccion { titulo: "En tus apps", cosas: cinco(ordenar(dentro)) },
        Seccion { titulo: "Configuración", cosas: cinco(conf) },
    ];
    if conf_antes {
        r.rotate_right(1);
    }
    r.push(Seccion { titulo: "Archivos", cosas: buscar_archivos(archivos, &b, &pedidas) });
    r.push(Seccion {
        titulo: "Internet",
        cosas: vec![Cosa::Fila {
            texto: format!("Buscar «{}» en Google", busqueda.trim()),
            donde: String::new(),
            dibujo: Dibujo::Lupa,
            orden: vec!["xdg-open".into(), format!("https://www.google.com/search?q={}", codificar(busqueda.trim()))],
            archivo: None,
        }],
    });
    r.retain(|s| !s.cosas.is_empty());
    r
}

fn codificar(t: &str) -> String {
    t.bytes().map(|b| if b.is_ascii_alphanumeric() { (b as char).to_string() } else { format!("%{b:02X}") }).collect()
}

// ---------- Archivos ----------

pub struct Archivo {
    ruta: PathBuf,
    nombre: String,
    carpeta: bool,
    cuando: SystemTime,
}

fn buscar_archivos(todos: &[Archivo], b: &str, pedidas: &[&str]) -> Vec<Cosa> {
    if b.chars().count() < 2 || pedidas.is_empty() {
        return vec![];
    }
    let mut v: Vec<(u8, &Archivo)> = todos
        .iter()
        .filter(|a| pedidas.iter().all(|p| a.nombre.contains(p)))
        .map(|a| (if a.nombre.starts_with(b) { 0 } else if todas_en(pedidas, &palabras(&a.nombre)) { 1 } else { 2 }, a))
        .collect();
    v.sort_by_key(|(s, a)| (*s, std::cmp::Reverse(a.cuando)));
    let nombre = |p: Option<&Path>| p.and_then(Path::file_name).map(|n| n.to_string_lossy().into_owned()).unwrap_or_default();
    v.into_iter()
        .take(6)
        .map(|(_, a)| Cosa::Fila {
            texto: nombre(Some(&a.ruta)),
            donde: nombre(a.ruta.parent()),
            dibujo: if a.carpeta { Dibujo::Carpeta } else { Dibujo::Archivo },
            orden: vec!["xdg-open".into(), a.ruta.to_string_lossy().into_owned()],
            archivo: Some(a.ruta.clone()),
        })
        .collect()
}

/// Los nombres de lo que hay en la carpeta personal, sin lo oculto ni las carpetas de trabajo de los programas.
fn recorrer(casa: &Path) -> Vec<Archivo> {
    const FUERA: &[&str] = &["node_modules", "obj", "bin", "target", "build", "__pycache__", "venv", "site-packages", "snap"];
    const MAXIMO: usize = 200_000;
    let mut v = Vec::new();
    let mut pendientes = std::collections::VecDeque::from([(casa.to_owned(), 0)]);
    while let Some((dir, hondo)) = pendientes.pop_front() {
        for e in std::fs::read_dir(dir).into_iter().flatten().flatten() {
            let nombre = e.file_name().to_string_lossy().into_owned();
            // Los datos del enlace, no los de donde lleva: así no se dan vueltas.
            let Ok(m) = e.metadata() else { continue };
            if nombre.starts_with('.') || (m.is_dir() && FUERA.contains(&nombre.as_str())) {
                continue;
            }
            if v.len() >= MAXIMO {
                return v;
            }
            if m.is_dir() && hondo < 14 {
                pendientes.push_back((e.path(), hondo + 1));
            }
            v.push(Archivo { ruta: e.path(), nombre: texto(&nombre), carpeta: m.is_dir(), cuando: m.modified().unwrap_or(SystemTime::UNIX_EPOCH) });
        }
    }
    v
}

struct Lista {
    archivos: Arc<Vec<Archivo>>,
    leida: Option<Instant>,
}

static LISTA: Mutex<Option<Lista>> = Mutex::new(None);

pub fn archivos() -> Arc<Vec<Archivo>> {
    LISTA.lock().ok().and_then(|l| l.as_ref().map(|l| l.archivos.clone())).unwrap_or_default()
}

/// Vuelve a leerlos en segundo plano si la lista tiene ya unos minutos.
pub fn leer_archivos() {
    let Ok(mut l) = LISTA.lock() else { return };
    let vieja = l.as_ref().is_none_or(|l| l.leida.is_some_and(|t| t.elapsed() > Duration::from_secs(300)));
    let Some(casa) = std::env::var_os("HOME").filter(|_| vieja) else { return };
    // Sin hora: se está leyendo.
    let antes = l.take().map(|l| l.archivos).unwrap_or_default();
    *l = Some(Lista { archivos: antes, leida: None });
    std::thread::spawn(move || {
        let v = Arc::new(recorrer(Path::new(&casa)));
        if let Ok(mut l) = LISTA.lock() {
            *l = Some(Lista { archivos: v, leida: Some(Instant::now()) });
        }
    });
}

#[cfg(test)]
mod pruebas {
    use super::*;
    use crate::apps::leer;

    fn apps() -> Vec<App> {
        [
            ("firefox", "Name=Firefox\nExec=firefox %u\nCategories=Network;WebBrowser;\nActions=privada;\n[Desktop Action privada]\nName=New Private Window\nName[es]=Nueva ventana privada\nExec=firefox --private-window %u"),
            ("code", "Name=Visual Studio Code\nExec=code"),
            ("calc", "Name=LibreOffice Calc\nExec=calc\nCategories=Office;Spreadsheet;"),
            ("gnome-bluetooth-panel", "Name=Bluetooth\nExec=gnome-control-center bluetooth\nNoDisplay=true\nCategories=Settings;"),
            ("gnome-background-panel", "Name=Background\nName[es]=Apariencia\nKeywords[es]=fondo;pantalla;oscuro;\nExec=gnome-control-center background\nNoDisplay=true\nCategories=Settings;"),
            ("oculta", "Name=Fondo raro\nExec=x\nNoDisplay=true"),
        ]
        .iter()
        .map(|(id, t)| leer(id, &format!("[Desktop Entry]\n{t}")).unwrap())
        .collect()
    }

    fn titulos(b: &str) -> Vec<String> {
        let a = apps();
        resultados(&a, &[], b, 6)
            .into_iter()
            .flat_map(|s| s.cosas.into_iter().map(move |c| (s.titulo, c)))
            .map(|(t, c)| match c {
                Cosa::App(i) => a[i].nombre.clone(),
                Cosa::Fila { texto, .. } => format!("{t}: {texto}"),
            })
            .filter(|t| !t.starts_with("Internet"))
            .collect()
    }

    #[test]
    fn por_nombre_y_por_uso() {
        assert_eq!(titulos("vsc"), ["Visual Studio Code"]);
        assert_eq!(titulos("navegador"), ["Firefox"]);
        assert_eq!(titulos("hoja de cálculo"), ["LibreOffice Calc"]);
        assert_eq!(titulos("frefox"), ["Firefox"]);
        assert!(titulos("zzz").is_empty());
    }

    #[test]
    fn dentro_de_las_apps_y_ajustes() {
        assert_eq!(titulos("privada"), ["En tus apps: Nueva ventana privada"]);
        assert_eq!(titulos("firefox"), ["Firefox", "En tus apps: Nueva ventana privada"]);
        assert_eq!(titulos("bluetooth"), ["Configuración: Bluetooth"]);
        assert_eq!(titulos("fondo de pantalla"), ["Configuración: Apariencia"]);
    }

    #[test]
    fn la_orden_de_una_accion() {
        let r = resultados(&apps(), &[], "privada", 6);
        assert!(matches!(&r[0].cosas[0], Cosa::Fila { orden, .. } if *orden == ["firefox", "--private-window"]));
    }

    #[test]
    fn archivos_sin_lo_oculto() {
        let d = std::env::temp_dir().join(format!("dock-archivos-{}", std::process::id()));
        for c in ["Redes", ".oculta", "node_modules"] {
            std::fs::create_dir_all(d.join(c)).unwrap();
            std::fs::write(d.join(c).join("Práctica redes.pdf"), "").unwrap();
        }
        let v = recorrer(&d);
        std::fs::remove_dir_all(&d).unwrap();
        let r = buscar_archivos(&v, "redes", &["redes"]);
        assert_eq!(r.len(), 2);
        assert!(matches!(&r[0], Cosa::Fila { texto, dibujo: Dibujo::Carpeta, .. } if texto == "Redes"));
        assert_eq!(codificar("a ñ"), "a%20%C3%B1");
    }
}
