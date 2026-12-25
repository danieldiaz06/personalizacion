//! Lo que se habla con X11: crear ventanas transparentes, pintarlas y saber qué hay abierto.

use std::error::Error;
use tiny_skia::Pixmap;
use x11rb::connection::{Connection, RequestConnection};
use x11rb::protocol::randr::ConnectionExt as _;
use x11rb::protocol::shape::{self, ConnectionExt as _};
use x11rb::protocol::xproto::*;
use x11rb::rust_connection::RustConnection;
use x11rb::wrapper::ConnectionExt as _;

pub type R<T> = Result<T, Box<dyn Error>>;

x11rb::atom_manager! {
    pub Atomos: GalletaAtomos {
        UTF8_STRING,
        WM_CHANGE_STATE,
        _NET_ACTIVE_WINDOW,
        _NET_CLIENT_LIST,
        _NET_CLOSE_WINDOW,
        _NET_WM_DESKTOP,
        _NET_WM_ICON,
        _NET_WM_NAME,
        _NET_WM_STATE,
        _NET_WM_STATE_ABOVE,
        _NET_WM_STATE_SKIP_PAGER,
        _NET_WM_STATE_SKIP_TASKBAR,
        _NET_WM_STATE_STICKY,
        _NET_WM_STRUT,
        _NET_WM_STRUT_PARTIAL,
        _NET_WM_WINDOW_TYPE,
        _NET_WM_WINDOW_TYPE_DESKTOP,
        _NET_WM_WINDOW_TYPE_DOCK,
    }
}

#[derive(Clone, Copy, PartialEq, Debug)]
pub struct Caja {
    pub x: i32,
    pub y: i32,
    pub w: i32,
    pub h: i32,
}

pub struct X {
    pub c: RustConnection,
    pub raiz: Window,
    pub a: Atomos,
    /// Con compositor hay transparencia; sin él las ventanas se recortan con su forma.
    pub compositor: bool,
    pub escala: f32,
    pantalla: usize,
    visual: Visualid,
    mapa: Colormap,
    gc: Gcontext,
}

impl X {
    pub fn abrir() -> R<Self> {
        let (c, pantalla) = x11rb::connect(None)?;
        let s = c.setup().roots[pantalla].clone();
        let a = Atomos::new(&c)?.reply()?;
        c.extension_information(shape::X11_EXTENSION_NAME)?.ok_or("Falta la extensión Shape de X11.")?;
        let visual = s
            .allowed_depths
            .iter()
            .filter(|d| d.depth == 32)
            .flat_map(|d| &d.visuals)
            .find(|v| v.class == VisualClass::TRUE_COLOR && v.red_mask == 0xFF0000)
            .ok_or("Esta pantalla no admite ventanas transparentes de 32 bits.")?
            .visual_id;
        let mapa = c.generate_id()?;
        c.create_colormap(ColormapAlloc::NONE, mapa, s.root, visual)?;
        // El contexto de dibujo tiene que nacer de una superficie de 32 bits.
        let p = c.generate_id()?;
        c.create_pixmap(32, p, s.root, 1, 1)?;
        let gc = c.generate_id()?;
        c.create_gc(gc, p, &CreateGCAux::new())?;
        c.free_pixmap(p)?;
        c.change_window_attributes(s.root, &ChangeWindowAttributesAux::new().event_mask(EventMask::PROPERTY_CHANGE | EventMask::STRUCTURE_NOTIFY))?;
        let recursos = c.get_property(false, s.root, AtomEnum::RESOURCE_MANAGER, AtomEnum::STRING, 0, 1 << 16)?.reply()?.value;
        let ppp = String::from_utf8_lossy(&recursos).lines().find_map(|l| l.strip_prefix("Xft.dpi:").and_then(|v| v.trim().parse::<f32>().ok()));
        let mut x = Self { c, raiz: s.root, a, compositor: false, escala: (ppp.unwrap_or(96.0) / 96.0).clamp(1.0, 3.0), pantalla, visual, mapa, gc };
        x.compositor = x.hay_compositor();
        Ok(x)
    }

    pub fn hay_compositor(&self) -> bool {
        let f = || -> R<bool> {
            let a = self.c.intern_atom(false, format!("_NET_WM_CM_S{}", self.pantalla).as_bytes())?.reply()?.atom;
            Ok(self.c.get_selection_owner(a)?.reply()?.owner != x11rb::NONE)
        };
        f().unwrap_or(false)
    }

    /// El monitor principal y el alto de todo el escritorio.
    pub fn monitor(&self) -> (Caja, i32) {
        let f = || -> R<(Caja, i32)> {
            let g = self.c.get_geometry(self.raiz)?.reply()?;
            let todo = Caja { x: 0, y: 0, w: g.width.into(), h: g.height.into() };
            let m = self.c.randr_get_monitors(self.raiz, true).ok().and_then(|r| r.reply().ok()).map(|r| r.monitors).unwrap_or_default();
            let m = m.iter().find(|m| m.primary).or(m.first());
            Ok((m.map_or(todo, |m| Caja { x: m.x.into(), y: m.y.into(), w: m.width.into(), h: m.height.into() }), todo.h))
        };
        f().unwrap_or((Caja { x: 0, y: 0, w: 1280, h: 720 }, 720))
    }

    pub fn ventana(&self, b: Caja, suelta: bool) -> R<Window> {
        let v = self.c.generate_id()?;
        let aux = CreateWindowAux::new()
            .background_pixmap(x11rb::NONE)
            .border_pixel(0)
            .colormap(self.mapa)
            .override_redirect(u32::from(suelta))
            .event_mask(
                EventMask::EXPOSURE
                    | EventMask::BUTTON_PRESS
                    | EventMask::BUTTON_RELEASE
                    | EventMask::POINTER_MOTION
                    | EventMask::ENTER_WINDOW
                    | EventMask::LEAVE_WINDOW
                    | EventMask::KEY_PRESS,
            );
        self.c.create_window(32, v, self.raiz, b.x as i16, b.y as i16, b.w as u16, b.h as u16, 0, WindowClass::INPUT_OUTPUT, self.visual, &aux)?;
        self.c.change_property8(PropMode::REPLACE, v, AtomEnum::WM_CLASS, AtomEnum::STRING, b"dock\0dock\0")?;
        self.c.change_property8(PropMode::REPLACE, v, self.a._NET_WM_NAME, self.a.UTF8_STRING, b"Dock")?;
        Ok(v)
    }

    /// La ventana del Dock: en todos los escritorios, encima y fuera de la lista de tareas.
    pub fn como_dock(&self, v: Window) -> R<()> {
        let a = &self.a;
        self.c.change_property32(PropMode::REPLACE, v, a._NET_WM_WINDOW_TYPE, AtomEnum::ATOM, &[a._NET_WM_WINDOW_TYPE_DOCK])?;
        let estado = [a._NET_WM_STATE_ABOVE, a._NET_WM_STATE_STICKY, a._NET_WM_STATE_SKIP_TASKBAR, a._NET_WM_STATE_SKIP_PAGER];
        self.c.change_property32(PropMode::REPLACE, v, a._NET_WM_STATE, AtomEnum::ATOM, &estado)?;
        self.c.change_property32(PropMode::REPLACE, v, a._NET_WM_DESKTOP, AtomEnum::CARDINAL, &[u32::MAX])?;
        // WM_HINTS con «input» a falso: al pulsar el Dock, el teclado se queda en la ventana de antes.
        self.c.change_property32(PropMode::REPLACE, v, AtomEnum::WM_HINTS, AtomEnum::WM_HINTS, &[1, 0, 0, 0, 0, 0, 0, 0, 0])?;
        Ok(())
    }

    /// Reserva sitio abajo para que las ventanas maximizadas no tapen el Dock.
    pub fn reservar(&self, v: Window, alto: i32, m: Caja) -> R<()> {
        let (a, b) = (m.x.max(0) as u32, (m.x + m.w - 1).max(0) as u32);
        let h = alto.max(0) as u32;
        self.c.change_property32(PropMode::REPLACE, v, self.a._NET_WM_STRUT, AtomEnum::CARDINAL, &[0, 0, 0, h])?;
        self.c.change_property32(PropMode::REPLACE, v, self.a._NET_WM_STRUT_PARTIAL, AtomEnum::CARDINAL, &[0, 0, 0, h, 0, 0, 0, 0, 0, 0, a, b])?;
        Ok(())
    }

    /// `pulsable`: la parte que atiende al ratón; lo demás lo deja pasar.
    pub fn pintar(&self, v: Window, l: crate::dibujo::Lienzo, pulsable: Option<Caja>) -> R<()> {
        let (w, h) = (l.px.width() as u16, l.px.height() as u16);
        if self.compositor {
            let r = pulsable.map(|b| Rectangle { x: b.x as i16, y: b.y as i16, width: b.w.max(1) as u16, height: b.h.max(1) as u16 });
            let r = r.unwrap_or(Rectangle { x: 0, y: 0, width: w, height: h });
            self.c.shape_rectangles(shape::SO::SET, shape::SK::INPUT, ClipOrdering::UNSORTED, v, 0, 0, &[r])?;
        } else {
            self.c.shape_rectangles(shape::SO::SET, shape::SK::BOUNDING, ClipOrdering::UNSORTED, v, 0, 0, &silueta(&l.px))?;
        }
        self.c.put_image(ImageFormat::Z_PIXMAP, v, self.gc, w, h, 0, 0, 0, 32, &l.bgra())?;
        self.c.flush()?;
        Ok(())
    }

    // ---------- Ventanas de las demás apps ----------

    fn lista32(&self, v: Window, p: Atom, tipo: impl Into<Atom>, max: u32) -> Vec<u32> {
        let f = || -> R<Vec<u32>> { Ok(self.c.get_property(false, v, p, tipo, 0, max)?.reply()?.value32().map(|i| i.collect()).unwrap_or_default()) };
        f().unwrap_or_default()
    }

    /// Las abiertas, de la más antigua a la más nueva, sin paneles ni escritorios.
    pub fn abiertas(&self) -> Vec<Window> {
        let a = &self.a;
        let fuera = [a._NET_WM_WINDOW_TYPE_DOCK, a._NET_WM_WINDOW_TYPE_DESKTOP];
        let mut v = self.lista32(self.raiz, a._NET_CLIENT_LIST, AtomEnum::WINDOW, 4096);
        v.retain(|&w| {
            !self.lista32(w, a._NET_WM_WINDOW_TYPE, AtomEnum::ATOM, 32).iter().any(|t| fuera.contains(t))
                && !self.lista32(w, a._NET_WM_STATE, AtomEnum::ATOM, 32).contains(&a._NET_WM_STATE_SKIP_TASKBAR)
        });
        v
    }

    pub fn activa(&self) -> Window {
        self.lista32(self.raiz, self.a._NET_ACTIVE_WINDOW, AtomEnum::WINDOW, 1).first().copied().unwrap_or(0)
    }

    /// Los dos nombres de WM_CLASS, en minúsculas; el segundo es el de la app.
    pub fn clases(&self, v: Window) -> Vec<String> {
        let f = || -> R<Vec<u8>> { Ok(self.c.get_property(false, v, AtomEnum::WM_CLASS, AtomEnum::STRING, 0, 256)?.reply()?.value) };
        let t = f().unwrap_or_default();
        t.split(|b| *b == 0).filter(|p| !p.is_empty()).map(|p| String::from_utf8_lossy(p).to_lowercase()).collect()
    }

    pub fn titulo(&self, v: Window) -> String {
        let f = |p: Atom| -> R<Vec<u8>> { Ok(self.c.get_property(false, v, p, AtomEnum::ANY, 0, 256)?.reply()?.value) };
        let t = f(self.a._NET_WM_NAME).ok().filter(|t| !t.is_empty()).or_else(|| f(AtomEnum::WM_NAME.into()).ok()).unwrap_or_default();
        String::from_utf8_lossy(&t).into_owned()
    }

    /// El icono que trae la propia ventana, para las que no tienen app instalada.
    pub fn icono(&self, v: Window) -> Option<Pixmap> {
        icono_mayor(&self.lista32(v, self.a._NET_WM_ICON, AtomEnum::CARDINAL, 1 << 20))
    }

    fn avisar(&self, v: Window, tipo: Atom, datos: [u32; 5]) {
        let e = ClientMessageEvent::new(32, v, tipo, datos);
        let _ = self.c.send_event(false, self.raiz, EventMask::SUBSTRUCTURE_REDIRECT | EventMask::SUBSTRUCTURE_NOTIFY, e);
        let _ = self.c.flush();
    }

    /// El 2 quiere decir «lo pide una barra de tareas»: así el gestor no lo ignora.
    pub fn activar(&self, v: Window) {
        self.avisar(v, self.a._NET_ACTIVE_WINDOW, [2, 0, 0, 0, 0]);
    }

    pub fn minimizar(&self, v: Window) {
        self.avisar(v, self.a.WM_CHANGE_STATE, [3, 0, 0, 0, 0]);
    }

    pub fn cerrar(&self, v: Window) {
        self.avisar(v, self.a._NET_CLOSE_WINDOW, [0, 2, 0, 0, 0]);
    }
}

/// Los tramos opacos de cada fila; las filas iguales se juntan.
fn silueta(p: &Pixmap) -> Vec<Rectangle> {
    let w = p.width() as usize;
    let mut r: Vec<Rectangle> = Vec::new();
    let mut antes: Vec<(usize, usize)> = Vec::new();
    for (y, fila) in p.data().chunks_exact(w * 4).enumerate() {
        let mut tramos = Vec::new();
        let mut x = 0;
        while x < w {
            let opaco = |x: usize| fila[x * 4 + 3] > 127;
            let a = x;
            while x < w && opaco(x) {
                x += 1;
            }
            if x > a {
                tramos.push((a, x - a));
            }
            while x < w && !opaco(x) {
                x += 1;
            }
        }
        if tramos == antes && !tramos.is_empty() {
            let n = r.len();
            r[n - tramos.len()..].iter_mut().for_each(|t| t.height += 1);
        } else {
            r.extend(tramos.iter().map(|&(x, w)| Rectangle { x: x as i16, y: y as i16, width: w as u16, height: 1 }));
        }
        antes = tramos;
    }
    r
}

/// _NET_WM_ICON: ancho, alto y los colores ARGB, varias veces seguidas.
fn icono_mayor(mut d: &[u32]) -> Option<Pixmap> {
    let mut mejor: Option<(u32, &[u32])> = None;
    while let [w, h, resto @ ..] = d {
        let n = (*w as usize).checked_mul(*h as usize)?;
        if n == 0 || resto.len() < n {
            break;
        }
        if w == h && mejor.is_none_or(|m| *w > m.0) {
            mejor = Some((*w, &resto[..n]));
        }
        d = &resto[n..];
    }
    let (n, c) = mejor?;
    let mut p = Pixmap::new(n, n)?;
    for (q, c) in p.pixels_mut().iter_mut().zip(c) {
        *q = tiny_skia::ColorU8::from_rgba((c >> 16) as u8, (c >> 8) as u8, *c as u8, (c >> 24) as u8).premultiply();
    }
    Some(p)
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn elige_el_icono_mayor_y_aguanta_datos_rotos() {
        let mut d = vec![1, 1, 0xFF0000FF, 2, 2];
        d.extend([0xFFFF0000u32; 4]);
        assert_eq!(icono_mayor(&d).unwrap().width(), 2);
        assert_eq!(icono_mayor(&d).unwrap().pixel(0, 0).unwrap().red(), 255);
        assert!(icono_mayor(&[9, 9, 1]).is_none() && icono_mayor(&[u32::MAX, u32::MAX, 0]).is_none());
    }

    #[test]
    fn silueta_junta_filas() {
        let mut l = crate::dibujo::Lienzo::nuevo(10, 10);
        l.caja((2.0, 2.0, 6.0, 6.0), 0.0, 0xFF000000);
        let r = silueta(&l.px);
        assert_eq!(r.len(), 1);
        assert_eq!((r[0].x, r[0].y, r[0].width, r[0].height), (2, 2, 6, 6));
    }
}
