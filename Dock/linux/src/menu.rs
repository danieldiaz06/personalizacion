//! Lo que se abre encima del Dock: el menú de apps y los menús del clic derecho.

use crate::apps::{self, App};
use crate::dibujo::{self, Lienzo};
use crate::x::{Caja, R, X};
use ab_glyph::FontRef;
use tiny_skia::Pixmap;
use x11rb::connection::Connection;
use x11rb::protocol::xproto::*;

pub const COLUMNAS: usize = 6;
pub const FILAS: usize = 4;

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
    Apps { busqueda: String, todas: Vec<App>, lista: Vec<usize>, elegida: usize, fila: usize },
    Lista { lineas: Vec<Linea>, elegida: Option<usize> },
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
}

impl Menu {
    /// `centro` y `base`: el punto sobre el que se apoya.
    pub fn abrir(x: &X, que: Contenido, centro: i32, base: i32, m: Caja, f: &FontRef) -> R<Self> {
        let e = x.escala;
        let (w, h) = match &que {
            Contenido::Apps { .. } => (680.0 * e, (76.0 + FILAS as f32 * 112.0 + 16.0) * e),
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
        if let Contenido::Apps { busqueda, todas, lista, elegida, fila } = &mut self.que {
            *lista = (0..todas.len()).filter(|&i| todas[i].visible && apps::coincide(&todas[i].nombre, busqueda)).collect();
            (*elegida, *fila) = (0, 0);
        }
    }

    pub fn pintar(&self, x: &X, f: &FontRef, mut icono: impl FnMut(&App) -> Pixmap) -> R<()> {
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
            Contenido::Apps { busqueda, todas, lista, elegida, fila } => {
                l.caja((20.0 * e, 18.0 * e, w - 40.0 * e, 42.0 * e), 12.0 * e, 0x22FFFFFF);
                let (t, c) = if busqueda.is_empty() { ("Buscar apps", 0xFFA9ADB4) } else { (busqueda.as_str(), 0xFFFFFFFF) };
                let fin = l.texto(f, 17.0 * e, (36.0 * e, 45.0 * e), t, c);
                let cursor = if busqueda.is_empty() { 34.0 * e } else { fin + 2.0 * e };
                l.caja((cursor, 29.0 * e, 1.5 * e, 21.0 * e), 0.0, 0xFF4DA3FF);
                if lista.is_empty() {
                    l.texto(f, 15.0 * e, (36.0 * e, 100.0 * e), "Ninguna app con ese nombre.", 0xFFA9ADB4);
                }
                for (n, &i) in lista.iter().enumerate().skip(fila * COLUMNAS).take(FILAS * COLUMNAS) {
                    let (cx, cy, cw, ch) = self.celda(n - fila * COLUMNAS);
                    if n == *elegida {
                        l.caja((cx, cy, cw, ch), 12.0 * e, 0x2EFFFFFF);
                    }
                    let tam = 60.0 * e;
                    l.imagen(&icono(&todas[i]), cx + (cw - tam) / 2.0, cy + 10.0 * e, tam);
                    let t = dibujo::que_quepa(f, 13.0 * e, &todas[i].nombre, cw - 8.0 * e);
                    l.texto(f, 13.0 * e, (cx + (cw - dibujo::ancho(f, 13.0 * e, &t)) / 2.0, cy + 91.0 * e), &t, 0xFFF2F2F4);
                }
                let filas = lista.len().div_ceil(COLUMNAS);
                if filas > FILAS {
                    let alto = FILAS as f32 * 112.0 * e;
                    let barra = alto * FILAS as f32 / filas as f32;
                    l.caja((w - 9.0 * e, 76.0 * e + (alto - barra) * *fila as f32 / (filas - FILAS) as f32, 4.0 * e, barra), 2.0 * e, 0x50FFFFFF);
                }
            }
        }
        x.pintar(self.ventana, l, None)
    }

    fn celda(&self, n: usize) -> (f32, f32, f32, f32) {
        let e = self.e;
        let w = (self.caja.w as f32 - 40.0 * e) / COLUMNAS as f32;
        (20.0 * e + (n % COLUMNAS) as f32 * w, (76.0 + (n / COLUMNAS) as f32 * 112.0) * e, w, 106.0 * e)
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
            Contenido::Apps { lista, fila, .. } => (0..FILAS * COLUMNAS).map(|n| (n, self.celda(n))).find_map(|(n, (cx, cy, cw, ch))| {
                let i = n + fila * COLUMNAS;
                (x >= cx && x < cx + cw && y >= cy && y < cy + ch && i < lista.len()).then_some(i)
            }),
        }
    }

    /// Devuelve si hay que volver a pintar.
    pub fn raton(&mut self, x: i32, y: i32) -> bool {
        let donde = self.en(x, y);
        match &mut self.que {
            Contenido::Lista { elegida, .. } => std::mem::replace(elegida, donde) != donde,
            Contenido::Apps { elegida, .. } => donde.is_some_and(|d| std::mem::replace(elegida, d) != d),
        }
    }

    pub fn pulsar(&mut self, boton: u8, x: i32, y: i32) -> Paso {
        if x < 0 || y < 0 || x >= self.caja.w || y >= self.caja.h {
            return Paso::Cerrar;
        }
        let donde = self.en(x, y);
        match (&mut self.que, boton) {
            (Contenido::Apps { lista, fila, .. }, 4 | 5) => {
                let max = lista.len().div_ceil(COLUMNAS).saturating_sub(FILAS);
                *fila = if boton == 4 { fila.saturating_sub(1) } else { (*fila + 1).min(max) };
                Paso::Sigue
            }
            (Contenido::Apps { todas, lista, .. }, 1 | 3) => match donde.map(|d| todas[lista[d]].id.clone()) {
                Some(id) if boton == 1 => Paso::Hacer(Accion::Abrir(id)),
                Some(id) => Paso::Opciones(id, x),
                None => Paso::Sigue,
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
            Contenido::Apps { busqueda, todas, lista, elegida, fila } => {
                if INTRO.contains(&k) {
                    return lista.get(*elegida).map_or(Paso::Sigue, |&i| Paso::Hacer(Accion::Abrir(todas[i].id.clone())));
                }
                let ultima = lista.len().saturating_sub(1);
                match k {
                    IZQ => *elegida = elegida.saturating_sub(1),
                    DER => *elegida = (*elegida + 1).min(ultima),
                    ARR => *elegida = elegida.checked_sub(COLUMNAS).unwrap_or(*elegida),
                    ABA => *elegida = (*elegida + COLUMNAS).min(ultima),
                    _ => {
                        if k == 0xff08 {
                            busqueda.pop();
                        } else if let Some(c) = letra(k) {
                            busqueda.push(c);
                        } else {
                            return Paso::Sigue;
                        }
                        self.filtrar();
                        return Paso::Sigue;
                    }
                }
                let suya = *elegida / COLUMNAS;
                *fila = (*fila).clamp((suya + 1).saturating_sub(FILAS), suya);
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
        let que = Contenido::Apps { busqueda: String::new(), todas, lista: vec![], elegida: 0, fila: 0 };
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
        let Contenido::Apps { elegida, fila, .. } = &m.que else { panic!() };
        assert_eq!((*elegida, *fila), (39, 3));
        // Y la primera celda visible es la de esa fila.
        assert!(matches!(m.pulsar(1, 30, 90), Paso::Hacer(Accion::Abrir(id)) if id == "a18"));
    }

    #[test]
    fn sin_resultados_no_falla() {
        let mut m = menu(3);
        m.tecla('z' as u32);
        for k in [0xff51, 0xff52, 0xff53, 0xff54, 0xff0d] {
            assert!(matches!(m.tecla(k), Paso::Sigue));
        }
        assert!(matches!(m.pulsar(1, 900, 10), Paso::Cerrar));
    }
}
