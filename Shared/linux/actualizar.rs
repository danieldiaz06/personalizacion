//! Actualización automática: baja la versión nueva de las Releases de GitHub, comprueba su SHA-256 y sustituye el
//! ejecutable. Descarga `curl`, así no hace falta ninguna librería de red.

use std::path::{Path, PathBuf};
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

static LISTA: AtomicBool = AtomicBool::new(false);

/// Ya está puesta la versión nueva, a falta de volver a abrir la app.
pub fn lista() -> bool {
    LISTA.load(Ordering::Relaxed)
}

/// Número de la compilación de GitHub Actions; 0 si se ha compilado en local (no se actualiza).
fn propia() -> u64 {
    option_env!("COMPILACION").and_then(|n| n.parse().ok()).unwrap_or(0)
}

/// Busca al arrancar y cada 6 horas. `plataforma` es el nombre del archivo en `actualizacion.json`.
pub fn iniciar(repo: &'static str, plataforma: &'static str) {
    if propia() == 0 {
        return;
    }
    let _ = std::thread::Builder::new().name("actualizar".into()).spawn(move || {
        std::thread::sleep(Duration::from_secs(20));
        while !lista() {
            if comprobar(repo, plataforma) == Some(true) {
                LISTA.store(true, Ordering::Relaxed);
            }
            std::thread::sleep(Duration::from_secs(6 * 3600));
        }
    });
}

/// Cambia este proceso por la versión recién puesta. Solo vuelve si falla.
#[allow(dead_code)]
pub fn reabrir() {
    use std::os::unix::process::CommandExt;
    // El archivo ya es otro: /proc/self/exe apunta al antiguo, borrado.
    if let Some(exe) = std::env::args_os().next().map(PathBuf::from).filter(|p| p.is_absolute() && p.exists()).or_else(ejecutable) {
        let _ = Command::new(exe).args(std::env::args_os().skip(1)).exec();
    }
}

fn ejecutable() -> Option<PathBuf> {
    let p = std::env::current_exe().ok()?;
    // Tras cambiar el archivo, Linux añade « (deleted)» al nombre.
    Some(PathBuf::from(p.to_string_lossy().trim_end_matches(" (deleted)")))
}

/// (compilación, nombre, SHA-256) del archivo de esta plataforma.
fn leer_ficha(texto: &str, plataforma: &str) -> Option<(u64, String, String)> {
    // La escribe nuestro propio flujo de GitHub, siempre con la misma forma: no hace falta un lector de JSON completo.
    let junto: String = texto.chars().filter(|c| !c.is_whitespace()).collect();
    let tras = |t: &str, clave: &str| t.split_once(clave).map(|(_, r)| r.to_owned());
    let numero = tras(&junto, "\"compilacion\":")?;
    let compilacion = numero.split(|c: char| !c.is_ascii_digit()).next()?.parse().ok()?;
    let bloque = tras(&junto, &format!("\"{plataforma}\":{{"))?;
    let bloque = bloque.split('}').next()?;
    let campo = |clave: &str| Some(tras(bloque, &format!("\"{clave}\":\""))?.split('"').next()?.to_owned());
    let (nombre, suma) = (campo("nombre")?, campo("sha256")?);
    let nombre_valido = !nombre.is_empty() && nombre.chars().all(|c| c.is_ascii_alphanumeric() || "._-".contains(c));
    let suma_valida = suma.len() == 64 && suma.chars().all(|c| c.is_ascii_hexdigit());
    (nombre_valido && suma_valida).then_some((compilacion, nombre, suma))
}

/// `Some(true)` si se ha puesto una versión nueva; `None` si algo falla (sin red, sin permiso para escribir...).
fn comprobar(repo: &str, plataforma: &str) -> Option<bool> {
    let origen = format!("https://github.com/{repo}/releases/latest/download");
    let exe = ejecutable()?;
    let (nuevo, viejo) = (exe.with_extension("nuevo"), exe.with_extension("viejo"));
    bajar(&format!("{origen}/actualizacion.json"), &nuevo)?;
    let ficha = std::fs::read_to_string(&nuevo).ok();
    let _ = std::fs::remove_file(&nuevo);
    let (compilacion, nombre, suma) = leer_ficha(&ficha?, plataforma)?;
    if compilacion <= propia() {
        return Some(false);
    }
    bajar(&format!("{origen}/{nombre}"), &nuevo)?;
    if !sha256(&nuevo).is_some_and(|s| s.eq_ignore_ascii_case(&suma)) {
        let _ = std::fs::remove_file(&nuevo);
        return None;
    }
    {
        use std::os::unix::fs::PermissionsExt;
        std::fs::set_permissions(&nuevo, std::fs::Permissions::from_mode(0o755)).ok()?;
    }
    // Un ejecutable en marcha no se puede sobrescribir, pero sí cambiar de nombre.
    std::fs::rename(&exe, &viejo).ok()?;
    if std::fs::rename(&nuevo, &exe).is_err() {
        let _ = std::fs::rename(&viejo, &exe);
        return None;
    }
    let _ = std::fs::remove_file(&viejo);
    Some(true)
}

fn bajar(url: &str, destino: &Path) -> Option<()> {
    let r = Command::new("curl")
        .args(["-fsSL", "--proto", "=https", "--max-time", "600", "-o"])
        .arg(destino)
        .arg(url)
        .status()
        .ok()?;
    r.success().then_some(())
}

fn sha256(archivo: &Path) -> Option<String> {
    let r = Command::new("sha256sum").arg(archivo).output().ok()?;
    let t = String::from_utf8(r.stdout).ok()?;
    // Con nombres raros, sha256sum antepone una barra invertida.
    Some(t.split_whitespace().next()?.trim_start_matches('\\').to_owned())
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn lee_la_ficha_de_su_plataforma() {
        let s = "ab".repeat(32);
        let t = format!(
            "{{\"compilacion\": 12, \"archivos\": {{\"windows\": {{\"nombre\":\"Programa.exe\",\"sha256\":\"{s}\"}},\n\"linux\":{{\"nombre\":\"Programa-x86_64\",\"sha256\":\"{s}\"}}}}}}"
        );
        assert_eq!(leer_ficha(&t, "linux"), Some((12, "Programa-x86_64".into(), s.clone())));
        assert_eq!(leer_ficha(&t, "windows"), Some((12, "Programa.exe".into(), s)));
        assert_eq!(leer_ficha(&t, "android"), None);
        assert_eq!(leer_ficha(&t.replace("Programa.exe", "../otro.exe"), "windows"), None);
    }

    #[test]
    fn calcula_el_sha256() {
        let f = std::env::temp_dir().join(format!("actualizar-sha-{}", std::process::id()));
        std::fs::write(&f, "abc").unwrap();
        let s = sha256(&f).unwrap();
        std::fs::remove_file(&f).unwrap();
        assert_eq!(s.to_lowercase(), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }
}
