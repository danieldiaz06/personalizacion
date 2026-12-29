//! Lo que se abre encima del Dock: el menú de apps y los menús del clic derecho.

use crate::apps::App;
use crate::buscar::{self, Archivo, Cosa, Dibujo};
use crate::dibujo::{self, Lienzo};
use crate::x::{Caja, R, X};
use ab_glyph::FontRef;
use std::path::PathBuf;
use std::sync::Arc;
use tiny_skia::{Pixmap, PixmapPaint, Transform};
use x11rb::connection::Connection;
use x11rb::protocol::xproto::*;

const COLUMNAS: usize = 6;
const FILAS: usize = 4;
/// Alto de una fila de iconos, de un título y de un resultado de una línea.
const FILA: f32 = 112.0;
const TITULO: f32 = 28.0;
const LINEA: f32 = 38.0;
/// Donde empieza la lista, bajo el buscador.
const ARRIBA: f32 = 76.0;

#[derive(Clone, PartialEq, Debug)]
pub enum Accion {
    Nada,
    Abrir(String),
    Ventana(u32),
    Cerrar(Vec<u32>),
    Fijar(String),
    Quitar(String),
    Tamano(f32),
    Ampliar,
    Ocultar,
    /// Pregunta antes: «Apagar» y la orden.
    Preguntar(&'static str, &'static [&'static str]),
    Orden(&'static [&'static str]),
    Lanzar(Vec<String>),
    Sesion,
    Salir,
}

pub struct Linea {
    pub texto: String,
    pub accion: Accion,
    pub marcada: bool,
}

pub fn linea(texto: impl Into<String>, accion: Accion) -> Linea {
    Linea { texto: texto.into(), accion, marcada: false }
}

pub enum Contenido {
    Apps(Apps),
    Lista { lineas: Vec<Linea>, elegida: Option<usize> },
}

/// Algo que se puede elegir y su sitio en la lista (sin contar lo que se ha bajado).
struct Sitio {
    caja: (f32, f32, f32, f32),
    cosa: Cosa,
}

pub struct Apps {
    busqueda: String,
    todas: Vec<App>,
    archivos: Arc<Vec<Archivo>>,
    lista: Vec<Sitio>,
    titulos: Vec<(f32, &'static str)>,
    elegida: usize,
    /// Cuánto se ha bajado y cuánto mide todo.
    baja: f32,
    alto: f32,
}

impl Apps {
    pub fn nueva(todas: Vec<App>) -> Self {
        Self { busqueda: String::new(), todas, archivos: Default::default(), lista: vec![], titulos: vec![], elegida: 0, baja: 0.0, alto: 0.0 }
    }

    /// Busca y coloca lo encontrado: las apps en cuadrícula y lo demás en líneas.
    fn colocar(&mut self, ancho: f32, e: f32) {
        (self.elegida, self.baja, self.alto) = (0, 0.0, 0.0);
        self.lista.clear();
        self.titulos.clear();
        let secciones = if self.busqueda.trim().is_empty() {
            let cosas = (0..self.todas.len()).filter(|&i| self.todas[i].visible).map(Cosa::App).collect();
            vec![buscar::Seccion { titulo: "", cosas }]
        } else {
            self.archivos = buscar::archivos();
            buscar::resultados(&self.todas, &self.archivos, &self.busqueda, COLUMNAS)
        };
        let columna = ancho / COLUMNAS as f32;
        for s in secciones {
            if !s.titulo.is_empty() {
                self.titulos.push((self.alto, s.titulo));
                self.alto += TITULO * e;
            }
            let mut n = 0;
            for cosa in s.cosas {
                let caja = if matches!(cosa, Cosa::App(_)) {
                    let c = ((n % COLUMNAS) as f32 * columna, self.alto + (n / COLUMNAS) as f32 * FILA * e, columna, 106.0 * e);
                    n += 1;
                    c
                } else {
                    self.alto += LINEA * e;
                    (0.0, self.alto - LINEA * e, ancho, 36.0 * e)
                };
                self.lista.push(Sitio { caja, cosa });
            }
            self.alto += n.div_ceil(COLUMNAS) as f32 * FILA * e;
        }
    }

    fn bajar(&mut self, a: f32, e: f32) {
        self.baja = a.clamp(0.0, (self.alto - FILAS as f32 * FILA * e).max(0.0));
    }

    /// La que está más cerca en la fila de arriba o de abajo.
    fn vecina(&self, abajo: bool) -> usize {
        let Some(de) = self.lista.get(self.elegida) else { return 0 };
        let lejos = |s: &Sitio| if abajo { s.caja.1 - de.caja.1 } else { de.caja.1 - s.caja.1 };
        let otras = self.lista.iter().enumerate().filter(|(_, s)| lejos(s) > 1.0);
        otras.min_by(|(_, a), (_, b)| (lejos(a), (a.caja.0 - de.caja.0).abs()).partial_cmp(&(lejos(b), (b.caja.0 - de.caja.0).abs())).unwrap()).map_or(self.elegida, |x| x.0)
    }

    /// Deja a la vista la elegida, con el título de la lista si es de las primeras.
    fn seguir(&mut self, e: f32) {
        let Some(s) = self.lista.get(self.elegida) else { return };
        let (y, fin) = (s.caja.1, s.caja.1 + if matches!(s.cosa, Cosa::App(_)) { FILA } else { LINEA } * e);
        let y = if y <= self.lista[0].caja.1 { 0.0 } else { y };
        self.bajar(self.baja.clamp((fin - FILAS as f32 * FILA * e).min(y), y), e);
    }

    fn accion(&self, i: usize) -> Accion {
        match &self.lista[i].cosa {
            Cosa::App(a) => Accion::Abrir(self.todas[*a].id.clone()),
            Cosa::Fila { orden, .. } => Accion::Lanzar(orden.clone()),
        }
    }
}

pub struct Menu {
    pub ventana: Window,
    pub caja: Caja,
    pub que: Contenido,
    e: f32,
}

/// Qué ha pasado con una tecla o un clic.
pub enum Paso {
    Sigue,
    Cerrar,
    Hacer(Accion),
    /// Clic derecho en una app del menú.
    Opciones(String, i32),
    /// Y en un archivo.
    Archivo(PathBuf, i32),
}

impl Menu {
    /// `centro` y `base`: el punto sobre el que se apoya.
    pub fn abrir(x: &X, que: Contenido, centro: i32, base: i32, m: Caja, f: &FontRef) -> R<Self> {
        let e = x.escala;
        let (w, h) = match &que {
            Contenido::Apps(_) => (680.0 * e, (ARRIBA + FILAS as f32 * FILA + 16.0) * e),
            Contenido::Lista { lineas, .. } => {
                let ancho = lineas.iter().map(|l| dibujo::ancho(f, 14.0 * e, &l.texto)).fold(0.0, f32::max);
                ((ancho + 56.0 * e).clamp(180.0 * e, 380.0 * e), lineas.iter().map(|l| alto(l, e)).sum::<f32>() + 12.0 * e)
            }
        };
        let (w, h) = (w as i32, h as i32);
        let margen = 8;
        let caja = Caja { x: (centro - w / 2).clamp(m.x + margen, (m.x + m.w - w - margen).max(m.x + margen)), y: (base - h).max(m.y + margen), w, h };
        let ventana = x.ventana(caja, true)?;
        x.c.map_window(ventana)?;
        x.c.configure_window(ventana, &ConfigureWindowAux::new().stack_mode(StackMode::ABOVE))?;
        x.c.flush()?;
        let mut s = Self { ventana, caja, que, e };
        s.filtrar();
        // Todo el ratón y el teclado, para cerrarlo al pulsar fuera. Puede tardar si otro programa los suelta en ese momento.
        let mascara = EventMask::BUTTON_PRESS | EventMask::BUTTON_RELEASE | EventMask::POINTER_MOTION;
        for _ in 0..20 {
            let a = x.c.grab_pointer(true, ventana, mascara, GrabMode::ASYNC, GrabMode::ASYNC, x11rb::NONE, x11rb::NONE, x11rb::CURRENT_TIME)?.reply()?;
            let b = x.c.grab_keyboard(true, ventana, x11rb::CURRENT_TIME, GrabMode::ASYNC, GrabMode::ASYNC)?.reply()?;
            if a.status == GrabStatus::SUCCESS && b.status == GrabStatus::SUCCESS {
                return Ok(s);
            }
            std::thread::sleep(std::time::Duration::from_millis(15));
        }
        s.cerrar(x);
        Err("Otro programa tiene el ratón o el teclado.".into())
    }

    pub fn cerrar(&self, x: &X) {
        let _ = x.c.ungrab_pointer(x11rb::CURRENT_TIME);
        let _ = x.c.ungrab_keyboard(x11rb::CURRENT_TIME);
        let _ = x.c.destroy_window(self.ventana);
        let _ = x.c.flush();
    }

    fn filtrar(&mut self) {
        let ancho = self.caja.w as f32 - 40.0 * self.e;
        if let Contenido::Apps(a) = &mut self.que {
            a.colocar(ancho, self.e);
        }
    }

    /// Las apps cuyo icono hace falta para pintar.
    pub fn a_la_vista(&self) -> Vec<&App> {
        let Contenido::Apps(a) = &self.que else { return vec![] };
        let hasta = a.baja + FILAS as f32 * FILA * self.e;
        let vistos = a.lista.iter().filter(|s| s.caja.1 + s.caja.3 > a.baja && s.caja.1 < hasta);
        vistos
            .filter_map(|s| match s.cosa {
                Cosa::App(i) | Cosa::Fila { dibujo: Dibujo::App(i), .. } => Some(&a.todas[i]),
                _ => None,
            })
            .collect()
    }

    pub fn pintar(&self, x: &X, f: &FontRef, icono: impl Fn(&App) -> Option<Pixmap>) -> R<()> {
        let e = self.e;
        let (w, h) = (self.caja.w as f32, self.caja.h as f32);
        let mut l = Lienzo::nuevo(self.caja.w as u32, self.caja.h as u32);
        if let Some(p) = dibujo::redondo(0.5, 0.5, w - 1.0, h - 1.0, 14.0 * e) {
            l.forma(&p, 0xF5202125);
            l.borde(&p, 0x30FFFFFF, 1.0);
        }
        match &self.que {
            Contenido::Lista { lineas, elegida } => {
                let mut y = 6.0 * e;
                for (i, n) in lineas.iter().enumerate() {
                    let alto = alto(n, e);
                    if n.texto.is_empty() {
                        l.caja((14.0 * e, y + alto / 2.0, w - 28.0 * e, 1.0), 0.0, 0x28FFFFFF);
                    } else {
                        if *elegida == Some(i) && n.accion != Accion::Nada {
                            l.caja((6.0 * e, y, w - 12.0 * e, alto), 8.0 * e, 0xFF0A6CDB);
                        }
                        if n.marcada {
                            l.circulo(16.0 * e, y + alto / 2.0, 3.0 * e, 0xFFFFFFFF);
                        }
                        let t = dibujo::que_quepa(f, 14.0 * e, &n.texto, w - 46.0 * e);
                        l.texto(f, 14.0 * e, (28.0 * e, y + alto / 2.0 + 5.0 * e), &t, if n.accion == Accion::Nada { 0xFFA9ADB4 } else { 0xFFFFFFFF });
                    }
                    y += alto;
                }
            }
            Contenido::Apps(a) => {
                l.caja((20.0 * e, 18.0 * e, w - 40.0 * e, 42.0 * e), 12.0 * e, 0x22FFFFFF);
                let (t, c) = if a.busqueda.is_empty() { ("Buscar apps, ajustes y archivos", 0xFFA9ADB4) } else { (a.busqueda.as_str(), 0xFFFFFFFF) };
                let fin = l.texto(f, 17.0 * e, (36.0 * e, 45.0 * e), t, c);
                let cursor = if a.busqueda.is_empty() { 34.0 * e } else { fin + 2.0 * e };
                l.caja((cursor, 29.0 * e, 1.5 * e, 21.0 * e), 0.0, 0xFF4DA3FF);
                // La lista va en su propio lienzo, para que lo que asoma a medias se corte en el borde.
                let alto = FILAS as f32 * FILA * e;
                let mut d = Lienzo::nuevo((w - 40.0 * e) as u32, alto as u32);
                for (y, t) in &a.titulos {
                    d.texto(f, 13.0 * e, (8.0 * e, y - a.baja + 18.0 * e), t, 0xFFA9ADB4);
                }
                for (n, s) in a.lista.iter().enumerate() {
                    let (cx, cy, cw, ch) = (s.caja.0, s.caja.1 - a.baja, s.caja.2, s.caja.3);
                    if cy + ch <= 0.0 || cy >= alto {
                        continue;
                    }
                    if n == a.elegida {
                        d.caja((cx, cy, cw, ch), if ch > 50.0 * e { 12.0 } else { 10.0 } * e, 0x2EFFFFFF);
                    }
                    match &s.cosa {
                        Cosa::App(i) => {
                            let tam = 60.0 * e;
                            if let Some(p) = icono(&a.todas[*i]) {
                                d.imagen(&p, cx + (cw - tam) / 2.0, cy + 10.0 * e, tam);
                            }
                            let t = dibujo::que_quepa(f, 13.0 * e, &a.todas[*i].nombre, cw - 8.0 * e);
                            d.texto(f, 13.0 * e, (cx + (cw - dibujo::ancho(f, 13.0 * e, &t)) / 2.0, cy + 91.0 * e), &t, 0xFFF2F2F4);
                        }
                        Cosa::Fila { texto, donde, dibujo, .. } => {
                            let (ix, iy, tam) = (cx + 11.0 * e, cy + 7.0 * e, 22.0 * e);
                            match dibujo {
                                Dibujo::App(i) => {
                                    if let Some(p) = icono(&a.todas[*i]) {
                                        d.imagen(&p, ix, iy, tam);
                                    }
                                }
                                Dibujo::Carpeta => d.carpeta(ix, iy, tam),
                                Dibujo::Archivo => d.hoja(ix, iy, tam),
                                Dibujo::Lupa => d.lupa(ix, iy, tam),
                            }
                            let base = cy + 23.0 * e;
                            let donde = dibujo::que_quepa(f, 13.0 * e, donde, 200.0 * e);
                            let suyo = dibujo::ancho(f, 13.0 * e, &donde);
                            d.texto(f, 13.0 * e, (cx + cw - 12.0 * e - suyo, base), &donde, 0xFFA9ADB4);
                            let t = dibujo::que_quepa(f, 14.0 * e, texto, cw - 72.0 * e - suyo);
                            d.texto(f, 14.0 * e, (cx + 44.0 * e, base), &t, 0xFFF2F2F4);
                        }
                    }
                }
                l.px.draw_pixmap((20.0 * e) as i32, (ARRIBA * e) as i32, d.px.as_ref(), &PixmapPaint::default(), Transform::identity(), None);
                if a.alto > alto + 1.0 {
                    let barra = alto * alto / a.alto;
                    l.caja((w - 9.0 * e, ARRIBA * e + (alto - barra) * a.baja / (a.alto - alto), 4.0 * e, barra), 2.0 * e, 0x50FFFFFF);
                }
            }
        }
        x.pintar(self.ventana, l, None)
    }

    /// Lo que hay debajo del ratón.
    fn en(&self, x: i32, y: i32) -> Option<usize> {
        let (x, y) = (x as f32, y as f32);
        match &self.que {
            Contenido::Lista { lineas, .. } => {
                let mut arriba = 6.0 * self.e;
                lineas.iter().position(|n| {
                    let a = alto(n, self.e);
                    arriba += a;
                    y >= arriba - a && y < arriba && !n.texto.is_empty()
                })
            }
            Contenido::Apps(a) => {
                let (x, y) = (x - 20.0 * self.e, y - ARRIBA * self.e);
                if y < 0.0 || y >= FILAS as f32 * FILA * self.e {
                    return None;
                }
                let y = y + a.baja;
                a.lista.iter().position(|s| x >= s.caja.0 && x < s.caja.0 + s.caja.2 && y >= s.caja.1 && y < s.caja.1 + s.caja.3)
            }
        }
    }

    /// Devuelve si hay que volver a pintar.
    pub fn raton(&mut self, x: i32, y: i32) -> bool {
        let donde = self.en(x, y);
        match &mut self.que {
            Contenido::Lista { elegida, .. } => std::mem::replace(elegida, donde) != donde,
            Contenido::Apps(a) => donde.is_some_and(|d| std::mem::replace(&mut a.elegida, d) != d),
        }
    }

    pub fn pulsar(&mut self, boton: u8, x: i32, y: i32) -> Paso {
        if x < 0 || y < 0 || x >= self.caja.w || y >= self.caja.h {
            return Paso::Cerrar;
        }
        let donde = self.en(x, y);
        match (&mut self.que, boton) {
            (Contenido::Apps(a), 4 | 5) => {
                let paso = if a.busqueda.is_empty() { FILA } else { LINEA * 2.0 } * self.e;
                a.bajar(if boton == 4 { a.baja - paso } else { a.baja + paso }, self.e);
                Paso::Sigue
            }
            (Contenido::Apps(a), 1) => donde.map_or(Paso::Sigue, |d| Paso::Hacer(a.accion(d))),
            (Contenido::Apps(a), 3) => match donde.map(|d| &a.lista[d].cosa) {
                Some(Cosa::App(i)) => Paso::Opciones(a.todas[*i].id.clone(), x),
                Some(Cosa::Fila { archivo: Some(p), .. }) => Paso::Archivo(p.clone(), x),
                _ => Paso::Sigue,
            },
            (Contenido::Lista { lineas, .. }, 1) => donde.map_or(Paso::Sigue, |d| hacer(&lineas[d].accion)),
            _ => Paso::Sigue,
        }
    }

    pub fn tecla(&mut self, k: u32) -> Paso {
        const ESC: u32 = 0xff1b;
        const INTRO: [u32; 2] = [0xff0d, 0xff8d];
        const IZQ: u32 = 0xff51;
        const ARR: u32 = 0xff52;
        const DER: u32 = 0xff53;
        const ABA: u32 = 0xff54;
        if k == ESC {
            return Paso::Cerrar;
        }
        match &mut self.que {
            Contenido::Lista { lineas, elegida } => {
                if INTRO.contains(&k) {
                    return elegida.map_or(Paso::Sigue, |i| hacer(&lineas[i].accion));
                }
                let n = lineas.len();
                let paso = if k == ABA { 1 } else if k == ARR { n - 1 } else { return Paso::Sigue };
                let mut i = elegida.unwrap_or(if k == ABA { n - 1 } else { 0 });
                for _ in 0..n {
                    i = (i + paso) % n;
                    if lineas[i].accion != Accion::Nada {
                        *elegida = Some(i);
                        break;
                    }
                }
            }
            Contenido::Apps(a) => {
                if INTRO.contains(&k) {
                    return if a.lista.is_empty() { Paso::Sigue } else { Paso::Hacer(a.accion(a.elegida)) };
                }
                match k {
                    IZQ => a.elegida = a.elegida.saturating_sub(1),
                    DER => a.elegida = (a.elegida + 1).min(a.lista.len().saturating_sub(1)),
                    ARR | ABA => a.elegida = a.vecina(k == ABA),
                    _ => {
                        if k == 0xff08 {
                            a.busqueda.pop();
                        } else if let Some(c) = letra(k) {
                            a.busqueda.push(c);
                        } else {
                            return Paso::Sigue;
                        }
                        self.filtrar();
                        return Paso::Sigue;
                    }
                }
                a.seguir(self.e);
            }
        }
        Paso::Sigue
    }
}

fn alto(l: &Linea, e: f32) -> f32 {
    if l.texto.is_empty() { 11.0 * e } else { 32.0 * e }
}

fn hacer(a: &Accion) -> Paso {
    if *a == Accion::Nada { Paso::Sigue } else { Paso::Hacer(a.clone()) }
}

/// El carácter de un código de tecla de X11.
fn letra(k: u32) -> Option<char> {
    match k {
        0x20..=0x7e | 0xa0..=0xff => char::from_u32(k),
        0xffb0..=0xffb9 => char::from_u32(k - 0xffb0 + 0x30),
        0x0100_0100..=0x0110_ffff => char::from_u32(k - 0x0100_0000),
        _ => None,
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    fn menu(n: usize) -> Menu {
        let todas = (0..n).map(|i| App { id: format!("a{i}"), nombre: format!("App {i}"), visible: true, ..Default::default() }).collect();
        let que = Contenido::Apps(Apps::nueva(todas));
        let mut m = Menu { ventana: 0, caja: Caja { x: 0, y: 0, w: 680, h: 540 }, que, e: 1.0 };
        m.filtrar();
        m
    }

    #[test]
    fn buscar_y_abrir_con_el_teclado() {
        let mut m = menu(40);
        for c in "app".chars() {
            m.tecla(c as u32);
        }
        m.tecla(0xff53);
        assert!(matches!(m.tecla(0xff0d), Paso::Hacer(Accion::Abrir(id)) if id == "a1"));
        assert!(matches!(m.tecla(0xff1b), Paso::Cerrar));
    }

    #[test]
    fn la_fila_sigue_a_la_elegida() {
        let mut m = menu(40);
        for _ in 0..10 {
            m.tecla(0xff54);
        }
        let Contenido::Apps(a) = &m.que else { panic!() };
        assert_eq!((a.elegida, a.baja), (36, 3.0 * FILA));
        // Y la primera celda visible es la de esa fila.
        assert!(matches!(m.pulsar(1, 30, 90), Paso::Hacer(Accion::Abrir(id)) if id == "a18"));
    }

    #[test]
    fn sin_resultados_no_falla() {
        let mut m = menu(0);
        for k in [0xff51, 0xff52, 0xff53, 0xff54, 0xff0d] {
            assert!(matches!(m.tecla(k), Paso::Sigue));
        }
        // Con algo escrito siempre queda buscarlo en internet.
        m.tecla('z' as u32);
        assert!(matches!(m.tecla(0xff0d), Paso::Hacer(Accion::Lanzar(o)) if o[1].ends_with("q=z")));
        assert!(matches!(m.pulsar(1, 900, 10), Paso::Cerrar));
    }
}
