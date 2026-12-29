//! Lienzo con formas, iconos y texto.

use ab_glyph::{Font, FontRef, ScaleFont};
use std::path::Path;
use tiny_skia::*;

pub struct Lienzo {
    pub px: Pixmap,
}

/// Rectángulo con las esquinas redondeadas.
pub fn redondo(x: f32, y: f32, w: f32, h: f32, r: f32) -> Option<tiny_skia::Path> {
    let r = r.min(w / 2.0).min(h / 2.0);
    let k = r * 0.5523;
    let (d, b) = (x + w, y + h);
    let mut p = PathBuilder::new();
    p.move_to(x + r, y);
    p.line_to(d - r, y);
    p.cubic_to(d - r + k, y, d, y + r - k, d, y + r);
    p.line_to(d, b - r);
    p.cubic_to(d, b - r + k, d - r + k, b, d - r, b);
    p.line_to(x + r, b);
    p.cubic_to(x + r - k, b, x, b - r + k, x, b - r);
    p.line_to(x, y + r);
    p.cubic_to(x, y + r - k, x + r - k, y, x + r, y);
    p.close();
    p.finish()
}

pub fn color(argb: u32) -> Color {
    Color::from_rgba8((argb >> 16) as u8, (argb >> 8) as u8, argb as u8, (argb >> 24) as u8)
}

pub fn fuente() -> FontRef<'static> {
    FontRef::try_from_slice(include_bytes!("../fuentes/texto.ttf")).expect("la fuente va incluida")
}

impl Lienzo {
    pub fn nuevo(w: u32, h: u32) -> Self {
        Self { px: Pixmap::new(w.max(1), h.max(1)).expect("medidas normales") }
    }

    pub fn forma(&mut self, p: &tiny_skia::Path, c: u32) {
        let mut t = Paint { anti_alias: true, ..Default::default() };
        t.set_color(color(c));
        self.px.fill_path(p, &t, FillRule::Winding, Transform::identity(), None);
    }

    pub fn borde(&mut self, p: &tiny_skia::Path, c: u32, grosor: f32) {
        let mut t = Paint { anti_alias: true, ..Default::default() };
        t.set_color(color(c));
        self.px.stroke_path(p, &t, &Stroke { width: grosor, line_cap: LineCap::Round, ..Default::default() }, Transform::identity(), None);
    }

    pub fn caja(&mut self, (x, y, w, h): (f32, f32, f32, f32), r: f32, c: u32) {
        if let Some(p) = redondo(x, y, w, h, r) {
            self.forma(&p, c);
        }
    }

    pub fn circulo(&mut self, x: f32, y: f32, r: f32, c: u32) {
        if let Some(p) = PathBuilder::from_circle(x, y, r) {
            self.forma(&p, c);
        }
    }

    pub fn imagen(&mut self, i: &Pixmap, x: f32, y: f32, tam: f32) {
        let e = tam / i.width() as f32;
        let p = PixmapPaint { quality: FilterQuality::Bilinear, ..Default::default() };
        self.px.draw_pixmap(0, 0, i.as_ref(), &p, Transform::from_row(e, 0.0, 0.0, e, x, y), None);
    }

    /// `y` es la línea base. Devuelve dónde acaba.
    pub fn texto(&mut self, f: &FontRef, tam: f32, (mut x, y): (f32, f32), t: &str, c: u32) -> f32 {
        let s = f.as_scaled(f.pt_to_px_scale(tam * 0.75).unwrap());
        let (w, h) = (self.px.width() as i32, self.px.height() as i32);
        let tinta = [c >> 16 & 255, c >> 8 & 255, c & 255, 255].map(|v| v as f32);
        let opaco = (c >> 24) as f32 / 255.0;
        for ch in t.chars() {
            let id = f.glyph_id(ch);
            if let Some(o) = f.outline_glyph(id.with_scale_and_position(s.scale, ab_glyph::point(x, y))) {
                let b = o.px_bounds();
                let datos = self.px.data_mut();
                o.draw(|gx, gy, v| {
                    let (px, py) = (b.min.x as i32 + gx as i32, b.min.y as i32 + gy as i32);
                    if px >= 0 && py >= 0 && px < w && py < h {
                        let i = ((py * w + px) * 4) as usize;
                        let a = v.min(1.0) * opaco;
                        for k in 0..4 {
                            datos[i + k] = (tinta[k] * a + datos[i + k] as f32 * (1.0 - a)).round() as u8;
                        }
                    }
                });
            }
            x += s.h_advance(id);
        }
        x
    }

    // Los símbolos de los resultados que no tienen icono propio.

    pub fn carpeta(&mut self, x: f32, y: f32, n: f32) {
        self.caja((x + n * 0.06, y + n * 0.14, n * 0.42, n * 0.3), n * 0.08, 0xFFD9A52E);
        self.caja((x + n * 0.06, y + n * 0.25, n * 0.88, n * 0.61), n * 0.09, 0xFFF6C544);
    }

    pub fn hoja(&mut self, x: f32, y: f32, n: f32) {
        self.caja((x + n * 0.17, y + n * 0.06, n * 0.66, n * 0.88), n * 0.1, 0xFFE6E7EA);
        for i in 0..4 {
            self.caja((x + n * 0.3, y + n * (0.26 + 0.15 * i as f32), n * if i == 3 { 0.24 } else { 0.4 }, n * 0.06), 0.0, 0xFF8A8D94);
        }
    }

    pub fn lupa(&mut self, x: f32, y: f32, n: f32) {
        if let Some(p) = PathBuilder::from_circle(x + n * 0.43, y + n * 0.43, n * 0.27) {
            self.borde(&p, 0xFFA9ADB4, n * 0.08);
        }
        let mut p = PathBuilder::new();
        p.move_to(x + n * 0.63, y + n * 0.63);
        p.line_to(x + n * 0.85, y + n * 0.85);
        if let Some(p) = p.finish() {
            self.borde(&p, 0xFFA9ADB4, n * 0.08);
        }
    }

    /// De RGBA (tiny-skia) a BGRA (X11).
    pub fn bgra(self) -> Vec<u8> {
        let mut v = self.px.take();
        v.as_chunks_mut::<4>().0.iter_mut().for_each(|p| p.swap(0, 2));
        v
    }
}

pub fn ancho(f: &FontRef, tam: f32, t: &str) -> f32 {
    let s = f.as_scaled(f.pt_to_px_scale(tam * 0.75).unwrap());
    t.chars().map(|c| s.h_advance(f.glyph_id(c))).sum()
}

/// Recorta con puntos suspensivos lo que no quepa.
pub fn que_quepa(f: &FontRef, tam: f32, t: &str, max: f32) -> String {
    if ancho(f, tam, t) <= max {
        return t.into();
    }
    let mut r: String = t.into();
    while !r.is_empty() && ancho(f, tam, &r) + ancho(f, tam, "…") > max {
        r.pop();
    }
    format!("{}…", r.trim_end())
}

/// Abre un PNG o un SVG a ese tamaño.
fn abrir(p: &Path, tam: u32) -> Option<Pixmap> {
    let datos = std::fs::read(p).ok()?;
    let mut r = Pixmap::new(tam, tam)?;
    if datos.starts_with(b"\x89PNG") {
        let i = Pixmap::decode_png(&datos).ok()?;
        let e = tam as f32 / i.width().max(i.height()) as f32;
        let q = PixmapPaint { quality: FilterQuality::Bicubic, ..Default::default() };
        // Se reduce a la mitad las veces que haga falta: de golpe se perderían líneas finas.
        let (mut i, mut e) = (i, e);
        while e < 0.5 {
            let mut m = Pixmap::new(i.width().div_ceil(2), i.height().div_ceil(2))?;
            m.draw_pixmap(0, 0, i.as_ref(), &PixmapPaint { quality: FilterQuality::Bilinear, ..Default::default() }, Transform::from_scale(0.5, 0.5), None);
            i = m;
            e *= 2.0;
        }
        let (dx, dy) = ((tam as f32 - i.width() as f32 * e) / 2.0, (tam as f32 - i.height() as f32 * e) / 2.0);
        r.draw_pixmap(0, 0, i.as_ref(), &q, Transform::from_row(e, 0.0, 0.0, e, dx, dy), None);
        return Some(r);
    }
    let t = resvg::usvg::Tree::from_data(&datos, &Default::default(), &Default::default()).ok()?;
    let e = tam as f32 / t.size().width().max(t.size().height());
    let (dx, dy) = ((tam as f32 - t.size().width() * e) / 2.0, (tam as f32 - t.size().height() * e) / 2.0);
    resvg::render(&t, Transform::from_row(e, 0.0, 0.0, e, dx, dy), &mut r.as_mut());
    Some(r)
}

/// ¿Llena ya un cuadrado? Entonces solo hay que redondearlo.
fn es_cuadrado(p: &Pixmap) -> bool {
    let n = p.width() as usize;
    let opaco = |x: usize, y: usize| p.data()[(y * n + x) * 4 + 3] > 200;
    // Puntos cerca de cada borde y de cada esquina.
    let (a, b, m) = (n * 7 / 100, n - 1 - n * 7 / 100, n / 2);
    let (c, d) = (n * 13 / 100, n - 1 - n * 13 / 100);
    [(a, m), (b, m), (m, a), (m, b), (c, c), (d, c), (c, d), (d, d)].iter().all(|&(x, y)| opaco(x, y))
}

/// El icono con la forma de macOS: los cuadrados se recortan y los demás van sobre una placa oscura.
pub fn icono(archivo: Option<&Path>, nombre: &str, tam: u32) -> Pixmap {
    let n = tam as f32;
    let mut l = Lienzo::nuevo(tam, tam);
    let placa = redondo(0.0, 0.0, n, n, n * 0.225).expect("medidas normales");
    let i = archivo.and_then(|p| abrir(p, tam));
    if let Some(i) = i.as_ref().filter(|i| es_cuadrado(i)) {
        // Se agranda un poco para que el borde transparente que traen muchos no se vea.
        let mut m = Mask::new(tam, tam).expect("medidas normales");
        m.fill_path(&placa, FillRule::Winding, true, Transform::identity());
        let e = 1.12;
        let d = n * (1.0 - e) / 2.0;
        let q = PixmapPaint { quality: FilterQuality::Bilinear, ..Default::default() };
        l.px.draw_pixmap(0, 0, i.as_ref(), &q, Transform::from_row(e, 0.0, 0.0, e, d, d), Some(&m));
        return l.px;
    }
    fondo_placa(&mut l, &placa, n);
    match i {
        Some(i) => l.imagen(&i, n * 0.13, n * 0.13, n * 0.74),
        None => {
            // Sin icono: la inicial.
            let f = fuente();
            let t: String = nombre.chars().next().unwrap_or('?').to_uppercase().collect();
            let w = ancho(&f, n * 0.55, &t);
            l.texto(&f, n * 0.55, ((n - w) / 2.0, n * 0.7), &t, 0xFFE6E7EA);
        }
    }
    l.px
}

/// Un icono que ya está abierto (el de una ventana), sobre la placa.
pub fn con_placa(i: &Pixmap, tam: u32) -> Pixmap {
    let n = tam as f32;
    let mut l = Lienzo::nuevo(tam, tam);
    fondo_placa(&mut l, &redondo(0.0, 0.0, n, n, n * 0.225).expect("medidas normales"), n);
    l.imagen(i, n * 0.13, n * 0.13, n * 0.74);
    l.px
}

fn fondo_placa(l: &mut Lienzo, placa: &tiny_skia::Path, n: f32) {
    let g = LinearGradient::new(
        Point::from_xy(0.0, 0.0),
        Point::from_xy(0.0, n),
        vec![GradientStop::new(0.0, color(0xFF4A4B51)), GradientStop::new(1.0, color(0xFF2C2D31))],
        SpreadMode::Pad,
        Transform::identity(),
    );
    if let Some(g) = g {
        l.px.fill_path(placa, &Paint { shader: g, anti_alias: true, ..Default::default() }, FillRule::Winding, Transform::identity(), None);
    }
}

/// El botón del menú: nueve puntos.
pub fn icono_menu(tam: u32) -> Pixmap {
    let n = tam as f32;
    let mut l = Lienzo::nuevo(tam, tam);
    fondo_placa(&mut l, &redondo(0.0, 0.0, n, n, n * 0.225).expect("medidas normales"), n);
    for i in 0..9 {
        let (x, y) = ((i % 3) as f32 - 1.0, (i / 3) as f32 - 1.0);
        let r = n * 0.055;
        l.caja((n / 2.0 + x * n * 0.18 - r, n / 2.0 + y * n * 0.18 - r, r * 2.0, r * 2.0), r * 0.7, 0xFFE6E7EA);
    }
    l.px
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn un_circulo_no_es_cuadrado_y_un_cuadrado_si() {
        let mut l = Lienzo::nuevo(100, 100);
        l.circulo(50.0, 50.0, 49.0, 0xFFFF0000);
        assert!(!es_cuadrado(&l.px));
        let mut l = Lienzo::nuevo(100, 100);
        l.caja((4.0, 4.0, 92.0, 92.0), 22.0, 0xFFFF0000);
        assert!(es_cuadrado(&l.px));
    }

    #[test]
    fn texto_recortado() {
        let f = fuente();
        assert_eq!(que_quepa(&f, 13.0, "Notas", 100.0), "Notas");
        let t = que_quepa(&f, 13.0, "Un nombre larguísimo de verdad", 90.0);
        assert!(t.ends_with('…') && ancho(&f, 13.0, &t) <= 90.0);
    }
}
