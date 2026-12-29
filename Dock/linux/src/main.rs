//! Un Dock al estilo de macOS para escritorios X11.

#[path = "../../../Shared/linux/actualizar.rs"]
mod actualizar;
mod ajustes;
mod apps;
mod buscar;
mod dibujo;
mod menu;
mod x;

use ab_glyph::FontRef;
use ajustes::Ajustes;
use apps::{App, Iconos};
use dibujo::Lienzo;
use menu::{Accion, Contenido, Linea, Menu, Paso, linea};
use std::collections::HashMap;
use std::os::fd::{AsRawFd};
use std::path::PathBuf;
use std::process::ExitCode;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::{Duration, Instant};
use tiny_skia::Pixmap;
use x::{Caja, R, X};
use x11rb::connection::Connection;
use x11rb::protocol::Event;
use x11rb::protocol::xproto::*;

const AYUDA: &str = "\
dock               abre el Dock
dock menu          abre el menú de apps (para ponerlo en un atajo de teclado)
dock salir         lo cierra
dock instalar      lo copia en ~/.local/bin y lo abre al iniciar sesión
dock desinstalar";

static SALIR: AtomicBool = AtomicBool::new(false);
static MENU: AtomicBool = AtomicBool::new(false);

extern "C" fn aviso(s: libc::c_int) {
    if s == libc::SIGUSR1 { &MENU } else { &SALIR }.store(true, Ordering::Relaxed);
}

/// Una casilla del Dock.
#[allow(clippy::large_enum_variant)] // son una docena
#[derive(Clone, PartialEq, Debug)]
enum Que {
    Menu,
    Raya,
    /// Fijada o abierta. Con `app` vacía es una ventana sin app instalada.
    App { app: Option<App>, clase: String, ventanas: Vec<u32>, fija: bool },
    Estado,
}

struct Dock {
    x: X,
    f: FontRef<'static>,
    v: Window,
    monitor: Caja,
    alto_total: i32,
    /// Dónde está la ventana en la pantalla.
    caja: Caja,
    ajustes: Ajustes,
    apps: Vec<App>,
    iconos: Iconos,
    hechos: HashMap<String, Pixmap>,
    casillas: Vec<Que>,
    activa: u32,
    raton: Option<(f32, f32)>,
    /// 0: iconos en su tamaño; 1: ampliados.
    crece: f32,
    /// 0: a la vista; 1: escondido.
    fuera: f32,
    saltos: HashMap<String, Instant>,
    arrastre: Option<(usize, f32, bool)>,
    menu: Option<Menu>,
    teclas: (u8, u8, Vec<u32>),
    estado: String,
    antes: Instant,
    pintar: bool,
    /// Hay que volver a pintar el menú.
    pintar_lista: bool,
}

impl Dock {
    fn nuevo() -> R<Self> {
        let mut x = X::abrir()?;
        // Al iniciar sesión, el compositor puede tardar un poco más que el Dock.
        let t = Instant::now();
        while !x.compositor && t.elapsed() < Duration::from_secs(2) {
            std::thread::sleep(Duration::from_millis(100));
            x.compositor = x.hay_compositor();
        }
        let (monitor, alto_total) = x.monitor();
        let caja = Caja { x: monitor.x, y: monitor.y + monitor.h - 10, w: 10, h: 10 };
        let v = x.ventana(caja, false)?;
        x.como_dock(v)?;
        let (min, max) = (x.c.setup().min_keycode, x.c.setup().max_keycode);
        let k = x.c.get_keyboard_mapping(min, max - min + 1)?.reply()?;
        let instaladas = apps::instaladas();
        let ajustes = Ajustes::cargar(&instaladas);
        let activa = x.activa();
        let mut d = Self {
            x,
            f: dibujo::fuente(),
            v,
            monitor,
            alto_total,
            caja,
            ajustes,
            apps: instaladas,
            iconos: Iconos::nuevo(),
            hechos: HashMap::new(),
            casillas: Vec::new(),
            activa,
            raton: None,
            crece: 0.0,
            fuera: 0.0,
            saltos: HashMap::new(),
            arrastre: None,
            menu: None,
            teclas: (min, k.keysyms_per_keycode, k.keysyms),
            estado: estado(),
            antes: Instant::now(),
            pintar: true,
            pintar_lista: false,
        };
        d.rehacer();
        d.x.c.map_window(v)?;
        // Algunos gestores recolocan la ventana al mostrarla.
        d.colocar()?;
        Ok(d)
    }

    // ---------- Medidas ----------

    fn tam(&self) -> f32 {
        self.ajustes.tamano * self.x.escala
    }

    fn margen(&self) -> f32 {
        8.0 * self.x.escala
    }

    /// Alto de la placa.
    fn placa(&self) -> f32 {
        self.tam() + self.margen() * 2.0 + 4.0 * self.x.escala
    }

    fn ancho_de(&self, q: &Que) -> f32 {
        match q {
            Que::Raya => 13.0 * self.x.escala,
            Que::Estado => self.estado.lines().map(|l| dibujo::ancho(&self.f, 13.0 * self.x.escala, l)).fold(0.0, f32::max) + 16.0 * self.x.escala,
            _ => self.tam() + 8.0 * self.x.escala,
        }
    }

    /// Principio y ancho de cada casilla, sin ampliar, desde el borde de la ventana.
    fn reposo(&self) -> Vec<(f32, f32)> {
        let anchos: Vec<f32> = self.casillas.iter().map(|q| self.ancho_de(q)).collect();
        let mut x = (self.caja.w as f32 - anchos.iter().sum::<f32>()) / 2.0;
        anchos
            .into_iter()
            .map(|w| {
                x += w;
                (x - w, w)
            })
            .collect()
    }

    /// Lo mismo con la ampliación del momento.
    fn ampliadas(&self) -> Vec<(f32, f32)> {
        let r = self.reposo();
        let Some((mx, _)) = self.raton.filter(|_| self.crece > 0.0) else { return r };
        let extra = (self.ajustes.ampliacion - 1.0) * self.crece;
        repartir(&r, &self.casillas.iter().map(|q| matches!(q, Que::Menu | Que::App { .. })).collect::<Vec<_>>(), mx, extra, self.tam())
    }

    fn colocar(&mut self) -> R<()> {
        let base: f32 = self.casillas.iter().map(|q| self.ancho_de(q)).sum::<f32>() + self.margen() * 2.0;
        let extra = (self.ajustes.ampliacion - 1.0) * self.tam();
        // Sitio a los lados para lo que crece y para los rótulos largos.
        let w = ((base + extra * 5.0 + 120.0 * self.x.escala) as i32).min(self.monitor.w);
        let h = (self.placa() + extra + self.margen() + 36.0 * self.x.escala) as i32;
        let hondo = (self.fuera * (self.placa() + self.margen() - 2.0)) as i32;
        let c = Caja { x: self.monitor.x + (self.monitor.w - w) / 2, y: self.monitor.y + self.monitor.h - h + hondo, w, h };
        self.caja = c;
        let aux = ConfigureWindowAux::new().x(c.x).y(c.y).width(c.w as u32).height(c.h as u32);
        self.x.c.configure_window(self.v, &aux)?;
        // WM_NORMAL_HINTS: la posición y el tamaño los decide el Dock.
        let mut n = [0u32; 18];
        (n[0], n[1], n[2], n[3], n[4]) = (0b1111, c.x as u32, c.y as u32, c.w as u32, c.h as u32);
        x11rb::wrapper::ConnectionExt::change_property32(&self.x.c, PropMode::REPLACE, self.v, AtomEnum::WM_NORMAL_HINTS, AtomEnum::WM_SIZE_HINTS, &n)?;
        let debajo = self.alto_total - (self.monitor.y + self.monitor.h);
        let alto = if self.ajustes.ocultar { 0 } else { debajo + (self.placa() + self.margen()) as i32 };
        self.x.reservar(self.v, alto, self.monitor)?;
        self.pintar = true;
        Ok(())
    }

    // ---------- Qué hay en el Dock ----------

    fn rehacer(&mut self) {
        let mut casillas = vec![Que::Menu];
        for id in &self.ajustes.apps {
            if let Some(a) = self.apps.iter().find(|a| a.id == *id) {
                casillas.push(Que::App { app: Some(a.clone()), clase: a.id.clone(), ventanas: vec![], fija: true });
            }
        }
        let fijas = casillas.len();
        for v in self.x.abiertas() {
            let c = self.x.clases(v);
            let clase = c.last().cloned().unwrap_or_default();
            let suya = casillas.iter_mut().find(|q| matches!(q, Que::App { app, clase: k, .. } if app.as_ref().is_some_and(|a| a.es_suya(&c)) || (app.is_none() && *k == clase)));
            if let Some(Que::App { ventanas, .. }) = suya {
                ventanas.push(v);
                continue;
            }
            // Las que se ven en el menú tienen preferencia sobre las auxiliares.
            let app = self.apps.iter().filter(|a| a.es_suya(&c)).max_by_key(|a| a.visible).cloned();
            let clase = app.as_ref().map_or(clase, |a| a.id.clone());
            casillas.push(Que::App { app, clase, ventanas: vec![v], fija: false });
        }
        if casillas.len() > fijas && fijas > 1 {
            casillas.insert(fijas, Que::Raya);
        }
        casillas.extend([Que::Raya, Que::Estado]);
        for q in &casillas {
            if let Que::App { clase, ventanas, .. } = q
                && !ventanas.is_empty()
            {
                self.saltos.remove(clase);
            }
        }
        if casillas != self.casillas {
            self.casillas = casillas;
            let _ = self.colocar();
        }
    }

    fn icono(&mut self, app: Option<&App>, clase: &str, ventana: Option<u32>) -> Pixmap {
        let grande = (self.tam() * self.ajustes.ampliacion).max(60.0 * self.x.escala).ceil() as u32;
        if let Some(p) = self.hechos.get(clase) {
            return p.clone();
        }
        let archivo = app.and_then(|a| self.iconos.archivo(&a.icono)).or_else(|| self.iconos.archivo(clase));
        let mut p = dibujo::icono(archivo.as_deref(), app.map_or(clase, |a| &a.nombre), grande);
        if archivo.is_none()
            && let Some(i) = ventana.and_then(|v| self.x.icono(v))
        {
            p = dibujo::con_placa(&i, grande);
        }
        self.hechos.insert(clase.into(), p.clone());
        p
    }

    fn nombre(&self, q: &Que) -> Option<String> {
        match q {
            Que::Menu => Some("Apps".into()),
            Que::App { app: Some(a), .. } => Some(a.nombre.clone()),
            Que::App { clase, ventanas, .. } => Some(ventanas.first().map(|v| self.x.titulo(*v)).filter(|t| !t.is_empty()).unwrap_or_else(|| clase.clone())),
            _ => None,
        }
    }

    // ---------- Dibujo ----------

    fn dibujar(&mut self) -> R<()> {
        let e = self.x.escala;
        let (tam, margen, placa) = (self.tam(), self.margen(), self.placa());
        let (w, h) = (self.caja.w as f32, self.caja.h as f32);
        let mut l = Lienzo::nuevo(self.caja.w as u32, self.caja.h as u32);
        let sitio = self.ampliadas();
        let (a, z) = (sitio[0].0 - margen, sitio.last().map_or(w, |s| s.0 + s.1) + margen);
        let arriba = h - margen - placa;
        if let Some(p) = dibujo::redondo(a, arriba, z - a, placa, 20.0 * e) {
            l.forma(&p, 0xD9242529);
            l.borde(&p, 0x38FFFFFF, 1.0);
        }
        let suelo = arriba + margen + tam;
        let sobre = self.debajo(&sitio);
        for (i, q) in self.casillas.clone().iter().enumerate() {
            let (x, ancho) = sitio[i];
            match q {
                Que::Raya => l.caja((x + ancho / 2.0, arriba + 12.0 * e, 1.0, placa - 24.0 * e), 0.0, 0x40FFFFFF),
                Que::Estado => {
                    let n = self.estado.lines().count() as f32;
                    for (k, t) in self.estado.lines().enumerate() {
                        let y = arriba + placa / 2.0 + (k as f32 - (n - 1.0) / 2.0) * 18.0 * e + 4.5 * e;
                        let tx = x + (ancho - dibujo::ancho(&self.f, 13.0 * e, t)) / 2.0;
                        l.texto(&self.f, 13.0 * e, (tx, y), t, 0xFFF2F2F4);
                    }
                }
                Que::Menu | Que::App { .. } => {
                    let lado = ancho - 8.0 * e;
                    let mut y = suelo - lado;
                    let p = if let Que::App { app, clase, ventanas, .. } = q {
                        if let Some(t) = self.saltos.get(clase) {
                            y -= (t.elapsed().as_secs_f32() * 5.5).sin().abs() * tam * 0.3;
                        }
                        if !ventanas.is_empty() {
                            let color = if ventanas.contains(&self.activa) { 0xFFFFFFFF } else { 0xFF9A9CA3 };
                            l.circulo(x + ancho / 2.0, suelo + 6.0 * e, 2.2 * e, color);
                        }
                        self.icono(app.as_ref(), clase, ventanas.first().copied())
                    } else {
                        self.hechos.entry("\0menu".into()).or_insert_with(|| dibujo::icono_menu((tam * self.ajustes.ampliacion).ceil() as u32)).clone()
                    };
                    l.imagen(&p, x + 4.0 * e, y, lado);
                    if sobre == Some(i)
                        && self.menu.is_none()
                        && let Some(t) = self.nombre(q)
                    {
                        let t = dibujo::que_quepa(&self.f, 13.0 * e, &t, 280.0 * e);
                        let tw = dibujo::ancho(&self.f, 13.0 * e, &t) + 20.0 * e;
                        let tx = (x + ancho / 2.0 - tw / 2.0).clamp(0.0, (w - tw).max(0.0));
                        // Bajo la placa del rótulo, para que se lea aunque el icono salte.
                        let ty = (suelo - lado - 34.0 * e).max(0.0);
                        l.caja((tx, ty, tw, 26.0 * e), 8.0 * e, 0xF0202125);
                        l.texto(&self.f, 13.0 * e, (tx + 10.0 * e, ty + 17.5 * e), &t, 0xFFFFFFFF);
                    }
                }
            }
        }
        // El borde de abajo de la pantalla también vale: es donde se tira el ratón sin mirar.
        let alto = if self.raton.is_some() { placa + (self.ajustes.ampliacion - 1.0) * self.crece * tam } else { placa };
        let y = (h - margen - alto) as i32;
        self.x.pintar(self.v, l, Some(Caja { x: a as i32, y, w: (z - a) as i32, h: h as i32 - y }))
    }

    fn debajo(&self, sitio: &[(f32, f32)]) -> Option<usize> {
        let (mx, _) = self.raton?;
        sitio.iter().position(|(x, w)| mx >= *x && mx < x + w).filter(|&i| matches!(self.casillas[i], Que::Menu | Que::App { .. }))
    }

    // ---------- Acciones ----------

    fn abrir_app(&mut self, id: &str) {
        if let Some(a) = self.apps.iter().find(|a| a.id == id) {
            a.abrir();
            self.saltos.insert(id.into(), Instant::now());
        }
    }

    fn pulsar(&mut self, i: usize, boton: u8) -> R<()> {
        let centro = self.caja.x + self.ampliadas()[i].0 as i32 + (self.tam() / 2.0) as i32;
        match (self.casillas[i].clone(), boton) {
            (Que::Menu, 1) => self.abrir_menu()?,
            (Que::App { clase, ventanas, .. }, 1) if ventanas.is_empty() => self.abrir_app(&clase),
            (Que::App { ventanas, .. }, 1) => match ventanas.iter().position(|v| *v == self.activa) {
                None => self.x.activar(*ventanas.last().unwrap()),
                Some(_) if ventanas.len() == 1 => self.x.minimizar(ventanas[0]),
                Some(k) => self.x.activar(ventanas[(k + 1) % ventanas.len()]),
            },
            (Que::App { app: Some(a), .. }, 2) => self.abrir_app(&a.id),
            (Que::App { app, ventanas, fija, .. }, 3) => {
                let mut l: Vec<Linea> = ventanas
                    .iter()
                    .map(|v| Linea { marcada: *v == self.activa, ..linea(Some(self.x.titulo(*v)).filter(|t| !t.is_empty()).unwrap_or("Ventana".into()), Accion::Ventana(*v)) })
                    .collect();
                if !l.is_empty() {
                    l.push(linea("", Accion::Nada));
                }
                if let Some(a) = app {
                    l.push(linea(if ventanas.is_empty() { "Abrir" } else { "Ventana nueva" }, Accion::Abrir(a.id.clone())));
                    l.push(if fija { linea("Quitar del Dock", Accion::Quitar(a.id)) } else { linea("Mantener en el Dock", Accion::Fijar(a.id)) });
                }
                if !ventanas.is_empty() {
                    l.push(linea(if ventanas.len() == 1 { "Cerrar" } else { "Cerrar todas" }, Accion::Cerrar(ventanas)));
                }
                self.mostrar(l, centro)?;
            }
            _ => {}
        }
        Ok(())
    }

    fn base(&self) -> i32 {
        self.monitor.y + self.monitor.h - (self.placa() + self.margen() * 2.0) as i32
    }

    fn mostrar(&mut self, lineas: Vec<Linea>, centro: i32) -> R<()> {
        self.cerrar_menu();
        let m = Menu::abrir(&self.x, Contenido::Lista { lineas, elegida: None }, centro, self.base(), self.monitor, &self.f)?;
        self.menu = Some(m);
        self.pintar_menu()
    }

    fn abrir_menu(&mut self) -> R<()> {
        self.cerrar_menu();
        // Por si se ha instalado o quitado algo desde la última vez.
        let nuevas = apps::instaladas();
        if nuevas != self.apps {
            self.apps = nuevas;
            self.hechos.clear();
            self.rehacer();
        }
        buscar::leer_archivos();
        let que = Contenido::Apps(menu::Apps::nueva(self.apps.clone()));
        self.menu = Some(Menu::abrir(&self.x, que, self.monitor.x + self.monitor.w / 2, self.base(), self.monitor, &self.f)?);
        self.pintar_menu()
    }

    fn cerrar_menu(&mut self) {
        if let Some(m) = self.menu.take() {
            m.cerrar(&self.x);
            self.raton = None;
            self.pintar = true;
        }
    }

    fn pintar_menu(&mut self) -> R<()> {
        let Some(m) = self.menu.take() else { return Ok(()) };
        let f = self.f.clone();
        // Los iconos se hacen antes: el menú está fuera de `self` mientras se pinta.
        let mut hechos = HashMap::new();
        for a in m.a_la_vista() {
            hechos.insert(a.id.clone(), self.icono(Some(a), &a.id, None));
        }
        let r = m.pintar(&self.x, &f, |a| hechos.get(&a.id).cloned());
        self.menu = Some(m);
        r
    }

    fn opciones(&self) -> Vec<Linea> {
        let a = &self.ajustes;
        let con = |t: &str, accion, marcada| Linea { marcada, ..linea(t, accion) };
        vec![
            con("Iconos pequeños", Accion::Tamano(40.0), a.tamano == 40.0),
            con("Iconos medianos", Accion::Tamano(48.0), a.tamano == 48.0),
            con("Iconos grandes", Accion::Tamano(64.0), a.tamano == 64.0),
            linea("", Accion::Nada),
            con("Ampliar al pasar el ratón", Accion::Ampliar, a.ampliacion > 1.0),
            con("Ocultar automáticamente", Accion::Ocultar, a.ocultar),
            linea("", Accion::Nada),
            linea("Sesión…", Accion::Sesion),
            linea("Cerrar el Dock", Accion::Salir),
        ]
    }

    fn hacer(&mut self, a: Accion) -> R<()> {
        let centro = self.menu.as_ref().map_or(self.monitor.x + self.monitor.w / 2, |m| m.caja.x + m.caja.w / 2);
        self.cerrar_menu();
        match a {
            Accion::Nada => return Ok(()),
            Accion::Abrir(id) => self.abrir_app(&id),
            Accion::Lanzar(o) => {
                apps::lanzar(&o);
                return Ok(());
            }
            Accion::Ventana(v) => self.x.activar(v),
            Accion::Cerrar(v) => v.into_iter().for_each(|v| self.x.cerrar(v)),
            Accion::Fijar(id) => {
                if !self.ajustes.apps.contains(&id) {
                    self.ajustes.apps.push(id);
                }
            }
            Accion::Quitar(id) => self.ajustes.apps.retain(|a| *a != id),
            Accion::Tamano(t) => self.ajustes.tamano = t,
            Accion::Ampliar => self.ajustes.ampliacion = if self.ajustes.ampliacion > 1.0 { 1.0 } else { 1.45 },
            Accion::Ocultar => self.ajustes.ocultar = !self.ajustes.ocultar,
            Accion::Sesion => {
                let l = vec![
                    linea("Bloquear", Accion::Orden(&["loginctl", "lock-session"])),
                    linea("Suspender", Accion::Orden(&["systemctl", "suspend"])),
                    linea("Reiniciar…", Accion::Preguntar("Reiniciar", &["systemctl", "reboot"])),
                    linea("Apagar…", Accion::Preguntar("Apagar", &["systemctl", "poweroff"])),
                ];
                return self.mostrar(l, centro);
            }
            Accion::Preguntar(que, orden) => {
                return self.mostrar(vec![linea("Guarda antes lo que tengas abierto.", Accion::Nada), linea(que, Accion::Orden(orden))], centro);
            }
            Accion::Orden(o) => {
                apps::lanzar(&o.iter().map(|s| s.to_string()).collect::<Vec<_>>());
                return Ok(());
            }
            Accion::Salir => {
                SALIR.store(true, Ordering::Relaxed);
                return Ok(());
            }
        }
        self.ajustes.guardar();
        self.hechos.clear();
        self.casillas.clear();
        self.rehacer();
        Ok(())
    }

    // ---------- Sucesos ----------

    fn tecla(&self, codigo: u8, mayus: bool) -> u32 {
        let (min, n, t) = (self.teclas.0, self.teclas.1 as usize, &self.teclas.2);
        let i = codigo.saturating_sub(min) as usize * n;
        let k = t.get(i + usize::from(mayus)).copied().unwrap_or(0);
        if k == 0 { t.get(i).copied().unwrap_or(0) } else { k }
    }

    fn suceso(&mut self, s: Event) -> R<()> {
        let mio = |v: Window| self.menu.as_ref().is_some_and(|m| m.ventana == v);
        match s {
            Event::KeyPress(k) if self.menu.is_some() => {
                let k = self.tecla(k.detail, u16::from(k.state) & 1 != 0);
                let p = self.menu.as_mut().unwrap().tecla(k);
                self.paso(p)?;
            }
            Event::ButtonPress(b) if self.menu.is_some() => {
                // Las coordenadas llegan respecto a la ventana que lo recibe: se pasan a las del menú.
                let m = self.menu.as_mut().unwrap();
                let p = m.pulsar(b.detail, i32::from(b.root_x) - m.caja.x, i32::from(b.root_y) - m.caja.y);
                self.paso(p)?;
            }
            Event::MotionNotify(b) if self.menu.is_some() => {
                let m = self.menu.as_mut().unwrap();
                if m.raton(i32::from(b.root_x) - m.caja.x, i32::from(b.root_y) - m.caja.y) {
                    self.pintar_lista = true;
                }
            }
            Event::Expose(e) if mio(e.window) => self.pintar_menu()?,
            Event::Expose(e) if e.window == self.v => self.pintar = true,
            Event::EnterNotify(e) if e.event == self.v && self.menu.is_none() => self.mover(e.event_x, e.event_y),
            Event::MotionNotify(e) if e.event == self.v => self.mover(e.event_x, e.event_y),
            Event::LeaveNotify(e) if e.event == self.v && self.arrastre.is_none() && e.mode == NotifyMode::NORMAL => {
                self.raton = None;
                self.pintar = true;
            }
            Event::ButtonPress(b) if b.event == self.v => {
                self.mover(b.event_x, b.event_y);
                match (self.debajo(&self.ampliadas()), b.detail) {
                    (Some(i), 1) => self.arrastre = Some((i, b.event_x.into(), false)),
                    (Some(i), 2) => self.pulsar(i, 2)?,
                    (Some(i), 3) if matches!(self.casillas[i], Que::App { .. }) => self.pulsar(i, 3)?,
                    (_, 3) => {
                        let l = self.opciones();
                        self.mostrar(l, b.root_x.into())?;
                    }
                    _ => {}
                }
            }
            Event::ButtonRelease(b) if b.event == self.v && b.detail == 1 => {
                if let Some((i, _, movido)) = self.arrastre.take() {
                    if movido {
                        self.ajustes.guardar();
                    } else if self.debajo(&self.ampliadas()) == Some(i) {
                        self.pulsar(i, 1)?;
                    }
                }
            }
            Event::PropertyNotify(p) if p.window == self.x.raiz => {
                if p.atom == self.x.a._NET_CLIENT_LIST {
                    self.rehacer();
                } else if p.atom == self.x.a._NET_ACTIVE_WINDOW {
                    self.activa = self.x.activa();
                    self.pintar = true;
                }
            }
            // Ha cambiado la resolución o el monitor.
            Event::ConfigureNotify(c) if c.window == self.x.raiz => {
                (self.monitor, self.alto_total) = self.x.monitor();
                self.colocar()?;
            }
            Event::MappingNotify(_) => {
                let (min, max) = (self.x.c.setup().min_keycode, self.x.c.setup().max_keycode);
                let k = self.x.c.get_keyboard_mapping(min, max - min + 1)?.reply()?;
                self.teclas = (min, k.keysyms_per_keycode, k.keysyms);
            }
            _ => {}
        }
        Ok(())
    }

    fn paso(&mut self, p: Paso) -> R<()> {
        match p {
            Paso::Sigue => {
                self.pintar_lista = true;
                Ok(())
            }
            Paso::Cerrar => {
                self.cerrar_menu();
                Ok(())
            }
            Paso::Hacer(a) => self.hacer(a),
            Paso::Archivo(p, x) => {
                let centro = self.menu.as_ref().map_or(0, |m| m.caja.x) + x;
                let con = |p: &std::path::Path| Accion::Lanzar(vec!["xdg-open".into(), p.to_string_lossy().into_owned()]);
                self.mostrar(vec![linea("Abrir", con(&p)), linea("Mostrar en la carpeta", con(p.parent().unwrap_or(&p)))], centro)
            }
            Paso::Opciones(id, x) => {
                let centro = self.menu.as_ref().map_or(0, |m| m.caja.x) + x;
                let fija = self.ajustes.apps.contains(&id);
                self.mostrar(vec![linea("Abrir", Accion::Abrir(id.clone())), if fija { linea("Quitar del Dock", Accion::Quitar(id)) } else { linea("Mantener en el Dock", Accion::Fijar(id)) }], centro)
            }
        }
    }

    fn mover(&mut self, x: i16, y: i16) {
        self.raton = Some((x.into(), y.into()));
        self.pintar = true;
        let Some((i, desde, movido)) = self.arrastre else { return };
        if !movido && (f32::from(x) - desde).abs() < 8.0 * self.x.escala {
            return;
        }
        self.arrastre = Some((i, desde, true));
        // Se cambia de sitio con la fijada sobre la que pasa.
        let Some(j) = self.debajo(&self.reposo()).filter(|&j| j != i) else { return };
        let fija = |q: &Que| if let Que::App { app: Some(a), fija: true, .. } = q { Some(a.id.clone()) } else { None };
        if let (Some(a), Some(b)) = (fija(&self.casillas[i]), fija(&self.casillas[j])) {
            let de = |id: &str| self.ajustes.apps.iter().position(|x| x == id);
            if let (Some(m), Some(n)) = (de(&a), de(&b)) {
                let q = self.ajustes.apps.remove(m);
                self.ajustes.apps.insert(n, q);
                self.arrastre = Some((j, desde, true));
                self.rehacer();
            }
        }
    }

    /// Avanza las animaciones. Devuelve si queda alguna en marcha.
    fn animar(&mut self) -> R<bool> {
        let dt = self.antes.elapsed().as_secs_f32().min(0.05);
        self.antes = Instant::now();
        let dentro = self.raton.is_some() && self.menu.is_none();
        let meta = f32::from(u8::from(dentro));
        let mut vivo = false;
        let mut acercar = |v: &mut f32, meta: f32, tiempo: f32| {
            let d = meta - *v;
            if d != 0.0 {
                *v = if d.abs() < 0.01 { meta } else { *v + d.signum() * (dt / tiempo).min(d.abs()) };
                vivo = true;
            }
            d != 0.0
        };
        self.pintar |= acercar(&mut self.crece, meta, 0.12);
        let meta = f32::from(u8::from(self.ajustes.ocultar && self.raton.is_none() && self.menu.is_none()));
        if acercar(&mut self.fuera, meta, 0.18) {
            self.colocar()?;
        }
        self.saltos.retain(|_, t| t.elapsed() < Duration::from_secs(4));
        if !self.saltos.is_empty() {
            (self.pintar, vivo) = (true, true);
        }
        Ok(vivo)
    }

    fn funcionar(&mut self, bloqueo: std::fs::File) -> R<()> {
        let mut bloqueo = Some(bloqueo);
        while !SALIR.load(Ordering::Relaxed) {
            while let Some(s) = self.x.c.poll_for_event()? {
                self.suceso(s)?;
            }
            // Una sola vez aunque se hayan pulsado varias teclas seguidas.
            if std::mem::take(&mut self.pintar_lista) {
                self.pintar_menu()?;
            }
            if MENU.swap(false, Ordering::Relaxed) {
                // La misma orden lo abre y lo cierra.
                if self.menu.is_some() { self.cerrar_menu() } else { self.abrir_menu()? }
            }
            let nuevo = estado();
            if nuevo != self.estado {
                let otro_ancho = nuevo.len() != self.estado.len();
                self.estado = nuevo;
                self.pintar = true;
                if otro_ancho {
                    self.colocar()?;
                }
            }
            let quieto = self.menu.is_none() && self.raton.is_none() && self.saltos.is_empty();
            if quieto && (actualizar::lista() || self.x.hay_compositor() != self.x.compositor) {
                bloqueo.take();
                actualizar::reabrir();
                return Err("No se ha podido volver a abrir el Dock.".into());
            }
            let vivo = self.animar()?;
            if std::mem::take(&mut self.pintar) {
                self.dibujar()?;
            }
            self.x.c.flush()?;
            // Sin animaciones, duerme hasta que pase algo.
            let mut p = libc::pollfd { fd: self.x.c.stream().as_raw_fd(), events: libc::POLLIN, revents: 0 };
            unsafe { libc::poll(&mut p, 1, if vivo { 12 } else { 2000 }) };
        }
        self.cerrar_menu();
        Ok(())
    }
}

/// Ampliación como la de macOS: crece lo cercano al ratón y lo demás se aparta, sin que se mueva el punto señalado.
fn repartir(reposo: &[(f32, f32)], crecen: &[bool], raton: f32, extra: f32, tam: f32) -> Vec<(f32, f32)> {
    let alcance = tam * 2.6;
    let anchos: Vec<f32> = reposo
        .iter()
        .zip(crecen)
        .map(|(&(x, w), &c)| {
            let d = ((x + w / 2.0 - raton).abs() / alcance).min(1.0);
            if c { w + tam * extra * (0.5 + 0.5 * (d * std::f32::consts::PI).cos()) } else { w }
        })
        .collect();
    let mut x = reposo[0].0;
    let mut r: Vec<(f32, f32)> = anchos
        .iter()
        .map(|w| {
            x += w;
            (x - w, *w)
        })
        .collect();
    let fin = reposo.last().map_or(0.0, |u| u.0 + u.1);
    let m = raton.clamp(reposo[0].0, fin);
    let i = reposo.iter().position(|(x, w)| m < x + w).unwrap_or(reposo.len() - 1);
    let mueve = m - (r[i].0 + (m - reposo[i].0) / reposo[i].1 * r[i].1);
    r.iter_mut().for_each(|s| s.0 += mueve);
    r
}

/// La hora, el día y la batería.
fn estado() -> String {
    let t = unsafe {
        let mut t: libc::tm = std::mem::zeroed();
        let s = libc::time(std::ptr::null_mut());
        libc::localtime_r(&s, &mut t);
        t
    };
    const DIAS: [&str; 7] = ["dom", "lun", "mar", "mié", "jue", "vie", "sáb"];
    let mut r = format!("{}:{:02}\n{} {}", t.tm_hour, t.tm_min, DIAS[t.tm_wday.clamp(0, 6) as usize], t.tm_mday);
    for d in std::fs::read_dir("/sys/class/power_supply").into_iter().flatten().flatten() {
        let leer = |n: &str| std::fs::read_to_string(d.path().join(n)).unwrap_or_default().trim().to_owned();
        // Los ratones y mandos inalámbricos también salen ahí, pero con «scope» de dispositivo.
        if leer("type") == "Battery" && leer("scope") != "Device" {
            r += &format!(" · {}{} %", if leer("status") == "Charging" { "+" } else { "" }, leer("capacity"));
            break;
        }
    }
    r
}

fn casa(r: &str) -> PathBuf {
    PathBuf::from(std::env::var_os("HOME").unwrap_or_default()).join(r)
}

/// Solo una copia por sesión: la abierta tiene el archivo bloqueado y escrito con su número de proceso.
fn unico() -> Result<std::fs::File, i32> {
    use std::io::{Read, Seek, Write};
    let dir = std::env::var_os("XDG_RUNTIME_DIR").map(PathBuf::from).filter(|d| d.is_dir()).unwrap_or_else(|| casa(".cache"));
    let _ = std::fs::create_dir_all(&dir);
    let mut f = std::fs::OpenOptions::new().read(true).write(true).create(true).truncate(false).open(dir.join("dock-abierto")).map_err(|_| 0)?;
    if unsafe { libc::flock(f.as_raw_fd(), libc::LOCK_EX | libc::LOCK_NB) } != 0 {
        let mut t = String::new();
        let _ = f.read_to_string(&mut t);
        return Err(t.trim().parse().unwrap_or(0));
    }
    let _ = f.set_len(0).and_then(|_| f.rewind()).and_then(|_| write!(f, "{}", std::process::id()));
    Ok(f)
}

fn avisar(senal: libc::c_int) -> R<()> {
    match unico() {
        Err(pid) if pid > 0 => {
            unsafe { libc::kill(pid, senal) };
            Ok(())
        }
        _ => Err("El Dock no está abierto.".into()),
    }
}

fn funcionar() -> R<()> {
    let bloqueo = unico().map_err(|_| "El Dock ya está abierto.")?;
    for s in [libc::SIGTERM, libc::SIGINT, libc::SIGHUP, libc::SIGUSR1] {
        unsafe { libc::signal(s, aviso as extern "C" fn(libc::c_int) as libc::sighandler_t) };
    }
    if std::env::var_os("DISPLAY").is_none() {
        return Err("Hace falta X11 o XWayland (no hay DISPLAY).".into());
    }
    let mut d = Dock::nuevo()?;
    actualizar::iniciar("danieldiaz06/personalizacion", "dock-linux");
    d.funcionar(bloqueo)
}

fn instalar() -> R<()> {
    let exe = casa(".local/bin/dock");
    let yo = std::env::current_exe()?;
    if yo != exe {
        std::fs::create_dir_all(exe.parent().unwrap())?;
        let nuevo = exe.with_extension("nuevo");
        std::fs::copy(&yo, &nuevo)?;
        std::fs::rename(&nuevo, &exe)?;
    }
    let icono = casa(".local/share/icons/hicolor/256x256/apps/dock-misapps.png");
    std::fs::create_dir_all(icono.parent().unwrap())?;
    std::fs::write(&icono, include_bytes!("../../assets/icono.png"))?;
    let t = format!("[Desktop Entry]\nType=Application\nName=Dock\nComment=Un Dock al estilo de macOS\nExec=\"{}\"\nIcon=dock-misapps\nCategories=Utility;\nTerminal=false\n", exe.display());
    for d in [".local/share/applications/dock-misapps.desktop", ".config/autostart/dock-misapps.desktop"] {
        std::fs::create_dir_all(casa(d).parent().unwrap())?;
        std::fs::write(casa(d), &t)?;
    }
    println!("Instalado. Se abrirá al iniciar sesión; para abrirlo ya: {}", exe.display());
    Ok(())
}

fn desinstalar() -> R<()> {
    let _ = avisar(libc::SIGTERM);
    for d in [
        ".local/bin/dock",
        ".local/share/applications/dock-misapps.desktop",
        ".config/autostart/dock-misapps.desktop",
        ".local/share/icons/hicolor/256x256/apps/dock-misapps.png",
    ] {
        let _ = std::fs::remove_file(casa(d));
    }
    println!("Dock desinstalado. Tus ajustes siguen en {}", casa(".config/dock").display());
    Ok(())
}

fn main() -> ExitCode {
    let a: Vec<String> = std::env::args().skip(1).collect();
    let r = match a.iter().map(String::as_str).collect::<Vec<_>>()[..] {
        [] => funcionar(),
        ["menu"] => avisar(libc::SIGUSR1),
        ["salir"] => avisar(libc::SIGTERM),
        ["instalar"] => instalar(),
        ["desinstalar"] => desinstalar(),
        _ => {
            println!("{AYUDA}");
            Ok(())
        }
    };
    match r {
        Ok(()) => ExitCode::SUCCESS,
        Err(e) => {
            eprintln!("{e}");
            ExitCode::FAILURE
        }
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn la_ampliacion_no_mueve_el_punto_senalado() {
        let r: Vec<(f32, f32)> = (0..10).map(|i| (i as f32 * 56.0, 56.0)).collect();
        for m in [0.0, 100.0, 281.0, 559.0] {
            let a = repartir(&r, &[true; 10], m, 0.45, 48.0);
            let i = r.iter().position(|(x, w)| m < x + w).unwrap();
            assert!(m >= a[i].0 - 0.01 && m <= a[i].0 + a[i].1 + 0.01);
            assert!(a.windows(2).all(|p| (p[0].0 + p[0].1 - p[1].0).abs() < 0.01));
            assert!(a[i].1 > 70.0);
        }
        assert_eq!(repartir(&r, &[true; 10], 100.0, 0.0, 48.0), r);
    }
}
