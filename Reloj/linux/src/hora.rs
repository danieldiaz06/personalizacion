//! La hora local, con la zona horaria del sistema.

pub struct Hora {
    pub hora: u32,
    pub minuto: u32,
    /// 0 = domingo.
    pub semana: usize,
    pub dia: u32,
    /// 0 = enero.
    pub mes: usize,
}

impl Hora {
    pub fn ahora() -> Self {
        unsafe {
            let t = libc::time(std::ptr::null_mut());
            let mut p: libc::tm = std::mem::zeroed();
            libc::localtime_r(&t, &mut p);
            Self { hora: p.tm_hour as u32, minuto: p.tm_min as u32, semana: p.tm_wday as usize, dia: p.tm_mday as u32, mes: p.tm_mon as usize }
        }
    }

    pub fn texto(&self) -> String {
        format!("{}:{:02}", self.hora, self.minuto)
    }

    /// «Domingo, 13 de diciembre»
    pub fn fecha(&self) -> String {
        const DIAS: [&str; 7] = ["Domingo", "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado"];
        const MESES: [&str; 12] =
            ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];
        format!("{}, {} de {}", DIAS[self.semana], self.dia, MESES[self.mes])
    }
}

#[cfg(test)]
mod pruebas {
    use super::*;

    #[test]
    fn se_escribe_en_espanol() {
        let h = Hora { hora: 9, minuto: 5, semana: 0, dia: 13, mes: 11 };
        assert_eq!(h.texto(), "9:05");
        assert_eq!(h.fecha(), "Domingo, 13 de diciembre");
    }
}
