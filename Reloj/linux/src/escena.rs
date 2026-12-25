//! Lo que se ve: la imagen, la hora y el sujeto delante de la hora.

use crate::ajustes::Ajustes;
use crate::hora::Hora;
use ab_glyph::{Font, FontRef, Glyph, Rect, ScaleFont};
use image::codecs::png::{CompressionType, FilterType as Filtro, PngEncoder};
use image::imageops::{self, FilterType};
use image::{ExtendedColorType, ImageEncoder, Rgb, RgbImage, RgbaImage};
use std::path::{Path, PathBuf};

const FINA: &[u8] = include_bytes!("../fuentes/fina.ttf");
const NORMAL: &[u8] = include_bytes!("../fuentes/normal.ttf");
const GRUESA: &[u8] = include_bytes!("../fuentes/gruesa.ttf");

pub struct Escena {
    ajustes: Ajustes,
    fondo: RgbImage,
    delante: Option<RgbaImage>,
    tinta: [f32; 3],
}

/// Resolución de la pantalla más grande que haya conectada.
fn pantalla() -> Option<(u32, u32)> {
    let mut mejor = None;
    for e in std::fs::read_dir("/sys/class/drm").ok()?.flatten() {
        let leer = |n| std::fs::read_to_string(e.path().join(n)).unwrap_or_default();
        if leer("status").trim() != "connected" {
            continue;
        }
        let modo = leer("modes").lines().next().and_then(|l| {
            let (w, h) = l.split_once('x')?;
            Some((w.parse::<u32>().ok()?, h.trim_end_matches(|c: char| !c.is_ascii_digit()).parse::<u32>().ok()?))
        });
        mejor = mejor.max(modo);
    }
    mejor
}

/// Abre por el contenido: muchos fondos llevan una extensión que no es la suya, o ninguna.
fn abrir(p: &Path) -> Option<image::DynamicImage> {
    image::ImageReader::open(p).ok()?.with_guessed_format().ok()?.decode().ok()
}

/// Tamaño y desplazamiento para llenar la pantalla sin deformar, como «Rellenar».
fn rellenar(img: (u32, u32), pantalla: (u32, u32)) -> (u32, u32, u32, u32) {
    let e = (pantalla.0 as f64 / img.0 as f64).max(pantalla.1 as f64 / img.1 as f64);
    let w = ((img.0 as f64 * e).round() as u32).max(pantalla.0);
    let h = ((img.1 as f64 * e).round() as u32).max(pantalla.1);
    (w, h, (w - pantalla.0) / 2, (h - pantalla.1) / 2)
}

impl Escena {
    pub fn nueva(ajustes: Ajustes, del_sistema: Option<PathBuf>) -> Self {
        let p = ajustes.pantalla.or_else(pantalla).unwrap_or((1920, 1080));
        let ruta = if ajustes.fondo.is_empty() { del_sistema } else { Some(PathBuf::from(&ajustes.fondo)) };
        let fondo = ruta.and_then(|r| abrir(&r)).map_or_else(
            || RgbImage::from_pixel(p.0, p.1, Rgb([30, 30, 30])),
            |i| {
                let (w, h, x, y) = rellenar((i.width(), i.height()), p);
                imageops::crop_imm(&imageops::resize(&i.to_rgb8(), w, h, FilterType::Lanczos3), x, y, p.0, p.1).to_image()
            },
        );
        let delante = ajustes.recorte_activo().and_then(abrir).map(|i| {
            let (w, h, x, y) = rellenar((i.width(), i.height()), p);
            imageops::crop_imm(&imageops::resize(&i.to_rgba8(), w, h, FilterType::Lanczos3), x, y, p.0, p.1).to_image()
        });
        let tinta = match ajustes.color.as_str() {
            "blanco" => [255.0; 3],
            "negro" => [20.0, 20.0, 22.0],
            _ => tono(&fondo, ajustes.posicion),
        };
        Self { ajustes, fondo, delante, tinta }
    }

    pub fn dibujar(&self, h: &Hora) -> RgbImage {
        let mut l = self.fondo.clone();
        let (ancho, alto) = (l.width() as f32, l.height() as f32);
        let datos = match self.ajustes.grosor.as_str() {
            "fina" => FINA,
            "gruesa" => GRUESA,
            _ => NORMAL,
        };
        let f = FontRef::try_from_slice(datos).expect("la fuente va incluida");
        // Se coloca por la tinta de las cifras, no por la caja del texto. Las cifras miden 0,727 de la letra.
        let (cifras, caja) = linea(&f, &h.texto(), alto * self.ajustes.tamano / 0.727 * f.height_unscaled() / f.units_per_em().unwrap());
        let arriba = (alto * self.ajustes.posicion - caja.height() / 2.0).min(alto * 0.96 - caja.height()).max(alto * 0.04);
        self.pintar(&mut l, &f, cifras, (ancho - caja.width()) / 2.0 - caja.min.x, arriba - caja.min.y, 1.0);

        if self.ajustes.fecha_visible {
            let f = FontRef::try_from_slice(NORMAL).expect("la fuente va incluida");
            let letra = (caja.height() * 0.15).max(14.0) * f.height_unscaled() / f.units_per_em().unwrap();
            let (letras, t) = linea(&f, &h.fecha(), letra);
            let y = (arriba - caja.height() * 0.13 - t.max.y).max(-t.min.y);
            self.pintar(&mut l, &f, letras, (ancho - t.width()) / 2.0 - t.min.x, y, 0.9);
        }
        if let Some(d) = &self.delante {
            for (p, q) in l.pixels_mut().zip(d.pixels()) {
                let a = q[3] as u32;
                for i in 0..3 {
                    p[i] = ((q[i] as u32 * a + p[i] as u32 * (255 - a) + 127) / 255) as u8;
                }
            }
        }
        l
    }

    fn pintar(&self, l: &mut RgbImage, f: &FontRef, letras: Vec<Glyph>, dx: f32, dy: f32, opacidad: f32) {
        let (w, h) = l.dimensions();
        for mut g in letras {
            g.position.x += dx;
            g.position.y += dy;
            let Some(o) = f.outline_glyph(g) else { continue };
            let b = o.px_bounds();
            o.draw(|x, y, v| {
                let (x, y) = (b.min.x as i64 + x as i64, b.min.y as i64 + y as i64);
                if x < 0 || y < 0 || x >= w as i64 || y >= h as i64 {
                    return;
                }
                let p = l.get_pixel_mut(x as u32, y as u32);
                let a = v.min(1.0) * opacidad;
                for i in 0..3 {
                    p[i] = (self.tinta[i] * a + p[i] as f32 * (1.0 - a)).round() as u8;
                }
            });
        }
    }

    /// Lo escribe entero antes de darle el nombre: el escritorio no debe leerlo a medias.
    pub fn guardar(&self, h: &Hora, salida: &Path) -> Result<(), String> {
        let l = self.dibujar(h);
        let nuevo = salida.with_extension("nuevo");
        let f = std::fs::File::create(&nuevo).map_err(|e| format!("{}: {e}", nuevo.display()))?;
        PngEncoder::new_with_quality(std::io::BufWriter::new(f), CompressionType::Fast, Filtro::Sub)
            .write_image(l.as_raw(), l.width(), l.height(), ExtendedColorType::Rgb8)
            .map_err(|e| e.to_string())?;
        std::fs::rename(&nuevo, salida).map_err(|e| e.to_string())
    }
}

/// Las letras de una línea y el rectángulo que ocupa su tinta.
fn linea(f: &FontRef, texto: &str, escala: f32) -> (Vec<Glyph>, Rect) {
    let s = f.as_scaled(escala);
    let mut x = 0.0;
    let mut caja: Option<Rect> = None;
    let mut letras = Vec::new();
    for c in texto.chars() {
        let id = f.glyph_id(c);
        let g = id.with_scale_and_position(escala, ab_glyph::point(x, 0.0));
        x += s.h_advance(id);
        if let Some(o) = f.outline_glyph(g.clone()) {
            let b = o.px_bounds();
            caja = Some(caja.map_or(b, |a| Rect {
                min: ab_glyph::point(a.min.x.min(b.min.x), a.min.y.min(b.min.y)),
                max: ab_glyph::point(a.max.x.max(b.max.x), a.max.y.max(b.max.y)),
            }));
        }
        letras.push(g);
    }
    (letras, caja.unwrap_or_default())
}

/// Color de la hora «a juego»: el medio de la franja donde va, más claro en una imagen oscura y más oscuro en una clara.
fn tono(img: &RgbImage, centro: f32) -> [f32; 3] {
    let (w, h) = img.dimensions();
    let (y0, y1) = ((h as f32 * (centro - 0.2).max(0.0)) as u32, (h as f32 * (centro + 0.2).min(1.0)) as u32);
    let mut suma = [0f64; 3];
    let mut n = 0f64;
    for y in (y0..y1).step_by(8) {
        for x in (w / 6..w - w / 6).step_by(8) {
            let p = img.get_pixel(x, y);
            (0..3).for_each(|i| suma[i] += p[i] as f64);
            n += 1.0;
        }
    }
    let (t, s, l) = a_hsl(suma.map(|c| (c / n.max(1.0) / 255.0) as f32));
    let s = (s * 0.95).min(0.75);
    let l = if l < 0.55 { (l + 0.26).min(0.8) } else { (l - 0.32).max(0.12) };
    de_hsl(t, s, l).map(|c| c * 255.0)
}

fn a_hsl([r, g, b]: [f32; 3]) -> (f32, f32, f32) {
    let (max, min) = (r.max(g).max(b), r.min(g).min(b));
    let l = (max + min) / 2.0;
    let d = max - min;
    if d == 0.0 {
        return (0.0, 0.0, l);
    }
    let s = if l > 0.5 { d / (2.0 - max - min) } else { d / (max + min) };
    let h = if max == r {
        (g - b) / d + if g < b { 6.0 } else { 0.0 }
    } else if max == g {
        (b - r) / d + 2.0
    } else {
        (r - g) / d + 4.0
    };
    (h / 6.0, s, l)
}

fn de_hsl(h: f32, s: f32, l: f32) -> [f32; 3] {
    let q = if l < 0.5 { l * (1.0 + s) } else { l + s - l * s };
    let p = 2.0 * l - q;
    [1.0 / 3.0, 0.0, -1.0 / 3.0].map(|d| {
        let t = (h + d).rem_euclid(1.0);
        if t < 1.0 / 6.0 {
            p + (q - p) * 6.0 * t
        } else if t < 0.5 {
            q
        } else if t < 2.0 / 3.0 {
            p + (q - p) * (2.0 / 3.0 - t) * 6.0
        } else {
            p
        }
    })
}

#[cfg(test)]
mod pruebas {
    use super::*;

    const HORA: Hora = Hora { hora: 12, minuto: 29, semana: 2, dia: 15, mes: 11 };

    fn escena(posicion: f32) -> Escena {
        let a = Ajustes { color: "blanco".into(), fecha_visible: false, posicion, pantalla: Some((640, 360)), ..Default::default() };
        Escena::nueva(a, None)
    }

    /// Filas de la imagen en las que hay tinta.
    fn filas(l: &RgbImage) -> (u32, u32) {
        let con: Vec<u32> = (0..l.height()).filter(|&y| (0..l.width()).any(|x| l.get_pixel(x, y)[0] > 200)).collect();
        (con[0], *con.last().unwrap())
    }

    #[test]
    fn las_cifras_miden_y_caen_donde_se_pide() {
        let (a, b) = filas(&escena(0.5).dibujar(&HORA));
        assert!((b - a).abs_diff(108) <= 4, "{a}-{b}"); // 30 % de 360
        assert!(((a + b) / 2).abs_diff(180) <= 2, "{a}-{b}");
        // Nunca se sale por abajo.
        assert!(filas(&escena(0.95).dibujar(&HORA)).1 < 350);
    }

    #[test]
    fn el_recorte_tapa_la_hora() {
        let mut e = escena(0.5);
        e.delante = Some(RgbaImage::from_fn(640, 360, |x, _| image::Rgba([10, 0, 0, if x < 320 { 255 } else { 0 }])));
        let l = e.dibujar(&HORA);
        assert!((0..320).all(|x| (0..360).all(|y| l.get_pixel(x, y)[0] == 10)));
        assert!((320..640).any(|x| l.get_pixel(x, 180)[0] == 255));
    }

    #[test]
    fn rellena_sin_deformar() {
        assert_eq!(rellenar((1000, 1000), (1920, 1080)), (1920, 1920, 0, 420));
        assert_eq!(rellenar((4000, 1000), (1920, 1080)), (4320, 1080, 1200, 0));
    }

    #[test]
    fn el_tono_contrasta() {
        let t = tono(&RgbImage::from_pixel(64, 64, Rgb([20, 20, 60])), 0.36);
        assert!(t[2] > 120.0 && t[2] > t[0]);
        assert!(tono(&RgbImage::from_pixel(64, 64, Rgb([230, 230, 230])), 0.36)[0] < 160.0);
    }
}
