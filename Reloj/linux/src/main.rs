//! La hora dentro del fondo de pantalla, con el sujeto de la foto por delante de los números.

#[path = "../../../Shared/linux/actualizar.rs"]
mod actualizar;
mod ajustes;
mod escena;
mod escritorio;
mod hora;

use ajustes::Ajustes;
use escena::Escena;
use escritorio::Escritorio;
use hora::Hora;
use std::path::{Path, PathBuf};
use std::process::ExitCode;
use std::sync::atomic::{AtomicBool, Ordering};
use std::time::Duration;

const AYUDA: &str = "\
reloj                       pone la hora en el fondo y se queda abierto
reloj salir                 lo cierra y devuelve tu fondo
reloj fondo IMAGEN          usa esa imagen («sistema»: el fondo que tengas puesto)
reloj recorte IMAGEN.png    la misma imagen sin el fondo: va delante de la hora («no» para quitarlo)
reloj posicion arriba|detras|centro|abajo
reloj tamano mediano|grande|enorme
reloj grosor fina|normal|gruesa
reloj color auto|blanco|negro
reloj fecha si|no
reloj pantalla ANCHOxALTO   si no acierta con la resolución («auto»)
reloj captura SALIDA.png    guarda la imagen y termina
reloj instalar              lo copia en ~/.local/bin y lo abre al iniciar sesión
reloj desinstalar";

static SALIR: AtomicBool = AtomicBool::new(false);

extern "C" fn al_terminar(_: libc::c_int) {
    SALIR.store(true, Ordering::Relaxed);
}

/// Solo una copia: la abierta tiene el archivo bloqueado y escrito con su número de proceso.
fn unico() -> Result<std::fs::File, i32> {
    use std::io::{Read, Seek, Write};
    use std::os::fd::AsRawFd;
    let ruta = ajustes::datos().join("abierto");
    let mut f = std::fs::OpenOptions::new().read(true).write(true).create(true).truncate(false).open(ruta).map_err(|_| 0)?;
    if unsafe { libc::flock(f.as_raw_fd(), libc::LOCK_EX | libc::LOCK_NB) } != 0 {
        let mut t = String::new();
        let _ = f.read_to_string(&mut t);
        return Err(t.trim().parse().unwrap_or(0));
    }
    let _ = f.set_len(0).and_then(|_| f.rewind()).and_then(|_| write!(f, "{}", std::process::id()));
    Ok(f)
}

fn funcionar() -> Result<(), String> {
    let bloqueo = unico().map_err(|_| "El reloj ya está abierto.")?;
    for s in [libc::SIGTERM, libc::SIGINT, libc::SIGHUP] {
        unsafe { libc::signal(s, al_terminar as extern "C" fn(libc::c_int) as libc::sighandler_t) };
    }
    let escritorio = Escritorio::detectar().ok_or("No sé poner el fondo en este escritorio. En X11 basta con instalar feh; en Sway, swaybg.")?;
    escritorio.recordar();
    actualizar::iniciar("danieldiaz06/personalizacion", "reloj-linux");

    let mut fecha = None;
    let mut escena: Option<Escena> = None;
    let mut puesto = None;
    let mut par = false;
    let mut resultado = Ok(());
    while !SALIR.load(Ordering::Relaxed) {
        // Los cambios que se hacen con «reloj color blanco» y demás se aplican al momento.
        let ahora_fecha = Ajustes::fecha();
        if escena.is_none() || ahora_fecha != fecha {
            fecha = ahora_fecha;
            escena = Some(Escena::nueva(Ajustes::cargar(), escritorio.original()));
            puesto = None;
        }
        let h = Hora::ahora();
        if puesto != Some((h.hora, h.minuto)) {
            puesto = Some((h.hora, h.minuto));
            // Dos nombres que se alternan: con el mismo, el escritorio cree que no ha cambiado.
            par = !par;
            let salida = ajustes::datos().join(if par { "fondo-a.png" } else { "fondo-b.png" });
            if let Err(e) = escena.as_ref().unwrap().guardar(&h, &salida) {
                resultado = Err(e);
                break;
            }
            escritorio.poner(&salida);
        }
        if actualizar::lista() {
            // La versión nueva vuelve a poner la hora ella misma.
            drop(bloqueo);
            actualizar::reabrir();
            return Err("No se ha podido abrir la versión nueva.".into());
        }
        std::thread::sleep(Duration::from_millis(500));
    }
    escritorio.devolver();
    resultado
}

fn salir() -> bool {
    match unico() {
        Err(pid) if pid > 0 => {
            unsafe { libc::kill(pid, libc::SIGTERM) };
            // Espera a que devuelva el fondo.
            (0..30).any(|_| {
                std::thread::sleep(Duration::from_millis(100));
                unico().is_ok()
            })
        }
        _ => false,
    }
}

fn casa(r: &str) -> PathBuf {
    PathBuf::from(std::env::var_os("HOME").unwrap_or_default()).join(r)
}

fn instalar() -> Result<(), String> {
    let e = |e: std::io::Error| e.to_string();
    let exe = casa(".local/bin/reloj");
    let yo = std::env::current_exe().map_err(e)?;
    if yo != exe {
        std::fs::create_dir_all(exe.parent().unwrap()).map_err(e)?;
        let nuevo = exe.with_extension("nuevo");
        std::fs::copy(&yo, &nuevo).and_then(|_| std::fs::rename(&nuevo, &exe)).map_err(e)?;
    }
    let icono = casa(".local/share/icons/hicolor/256x256/apps/reloj-fondo.png");
    std::fs::create_dir_all(icono.parent().unwrap()).and_then(|_| std::fs::write(&icono, include_bytes!("../../assets/icono.png"))).map_err(e)?;
    let t = format!(
        "[Desktop Entry]\nType=Application\nName=Reloj\nComment=La hora dentro del fondo de pantalla\nExec=\"{}\"\nIcon=reloj-fondo\nCategories=Utility;\nTerminal=false\n",
        exe.display()
    );
    for d in [".local/share/applications/reloj-fondo.desktop", ".config/autostart/reloj-fondo.desktop"] {
        std::fs::create_dir_all(casa(d).parent().unwrap()).and_then(|_| std::fs::write(casa(d), &t)).map_err(e)?;
    }
    println!("Instalado. Se abrirá al iniciar sesión; para abrirlo ya: {}", exe.display());
    Ok(())
}

fn desinstalar() -> Result<(), String> {
    salir();
    for d in [
        ".local/bin/reloj",
        ".local/share/applications/reloj-fondo.desktop",
        ".config/autostart/reloj-fondo.desktop",
        ".local/share/icons/hicolor/256x256/apps/reloj-fondo.png",
    ] {
        let _ = std::fs::remove_file(casa(d));
    }
    println!("Reloj desinstalado. Tus ajustes siguen en {}", ajustes::carpeta().display());
    Ok(())
}

fn main() -> ExitCode {
    let a: Vec<String> = std::env::args().skip(1).collect();
    let a: Vec<&str> = a.iter().map(String::as_str).collect();
    let r = match a[..] {
        [] => funcionar(),
        ["salir"] => {
            if !salir() {
                println!("El reloj no estaba abierto.");
            }
            Ok(())
        }
        ["instalar"] => instalar(),
        ["desinstalar"] => desinstalar(),
        ["captura", salida] => {
            let fondo = Escritorio::detectar().and_then(|e| e.original());
            Escena::nueva(Ajustes::cargar(), fondo).guardar(&Hora::ahora(), Path::new(salida))
        }
        [clave, valor] => {
            let mut s = Ajustes::cargar();
            s.cambiar(clave, valor).and_then(|_| s.guardar().map_err(|e| e.to_string()))
        }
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
