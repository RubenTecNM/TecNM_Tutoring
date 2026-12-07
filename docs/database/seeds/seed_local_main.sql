-- =============================================================================
-- SEMILLA LOCAL DE VERIFICACIÓN — BD tecnm_main (NO MONTAR EN PRODUCCIÓN)
-- Pobla ambos periodos (Febrero - Junio 2026 y Agosto 2026 - Enero 2027),
-- carreras, docentes, asignaturas y alumnos para pruebas locales completas.
-- =============================================================================
BEGIN;

INSERT INTO periodos (periodo_id, periodo, nombre_corto) VALUES
    (1, 'Feb-Jun 2026', 'FJ-2026'),
    (2, 'Ago-Ene 2026-2027', 'AE-2026')
ON CONFLICT (periodo_id) DO UPDATE SET
    periodo = EXCLUDED.periodo,
    nombre_corto = EXCLUDED.nombre_corto;

INSERT INTO departamentos (cve_depto, departamento) VALUES
    (1, 'Desarrollo Académico'),
    (2, 'Ingeniería Industrial'),
    (3, 'Sistemas y Computación')
ON CONFLICT (cve_depto) DO NOTHING;

INSERT INTO turnos (turno_id, turno) VALUES
    (1, 'Matutino'),
    (2, 'Nocturno')
ON CONFLICT (turno_id) DO NOTHING;

INSERT INTO estatus (estatus_id, estatus) VALUES
    ('VI', 'Vigente'),
    ('BT', 'Baja Temporal'),
    ('BD', 'Baja Definitiva')
ON CONFLICT (estatus_id) DO NOTHING;

INSERT INTO carreras (carrera_id, carrera, nombre_corto, modalidad, nivel, vigente) VALUES
    (1, 'Ingeniería Industrial', 'IND', 'Escolarizada', 'Licenciatura', true),
    (2, 'Ingeniería en Informática', 'INF', 'Escolarizada', 'Licenciatura', true),
    (3, 'Ingeniería Mecánica', 'MEC', 'Escolarizada', 'Licenciatura', true),
    (4, 'Ingeniería en Gestión Empresarial', 'IGE', 'Escolarizada', 'Licenciatura', true)
ON CONFLICT (carrera_id) DO NOTHING;

INSERT INTO plan_estudios (plan_est_id, carrera_id, plan_est, modalidad, vigente) VALUES
    (1, 1, 'IIND-2010-227', 'Escolarizada', true),
    (1, 2, 'IINF-2010-220', 'Escolarizada', true),
    (1, 3, 'IMEC-2010-228', 'Escolarizada', true),
    (1, 4, 'IGEM-2009-201', 'Escolarizada', true)
ON CONFLICT (plan_est_id, carrera_id) DO NOTHING;

INSERT INTO asignaturas (clave_materia, clave_oficial, asignatura, nombre_corto, creditos) VALUES
    ('ACF-0901', 'ACF-0901', 'Cálculo Diferencial', 'Cálculo Dif.', 5),
    ('ACF-0902', 'ACF-0902', 'Cálculo Integral', 'Cálculo Int.', 5),
    ('AED-1026', 'AED-1026', 'Estructura de Datos', 'Est. Datos', 5),
    ('INQ-1006', 'INQ-1006', 'Estadística Inferencial I', 'Estadística I', 4),
    ('AEC-1058', 'AEC-1058', 'Química', 'Química', 4),
    ('ACD-0908', 'ACD-0908', 'Desarrollo Sustentable', 'Des. Sust.', 5)
ON CONFLICT (clave_materia) DO NOTHING;

INSERT INTO docentes (clave, nombre, apellidos, sexo, correo, tipo, cve_depto, vigente) VALUES
    ('D0001', 'Carlos Alberto', 'Mendoza Gómez', 'M', 'usuario@tecnm.local', 'Docente', 2, true),
    ('D0002', 'Laura Elena', 'Sánchez Morales', 'F', 'usuario2@tecnm.local', 'Docente', 3, true),
    ('D0003', 'Roberto', 'García Villarreal', 'M', 'r.garcia@tecnm.local', 'Docente', 2, true),
    ('D0004', 'Patricia Guadalupe', 'Garza Reyes', 'F', 'p.garza@tecnm.local', 'Docente', 3, true)
ON CONFLICT (clave) DO UPDATE SET
    nombre = EXCLUDED.nombre,
    apellidos = EXCLUDED.apellidos,
    correo = EXCLUDED.correo,
    vigente = true;

INSERT INTO alumnos (
    matricula, apellidos, nombre, sexo, semestre, carrera_id, modalidad, plan_est_id,
    estatus_id, generacion, inscrito, turno_id, periodo_ingreso, correo, seccion
) VALUES
    ('23050001', 'Ríos Luna', 'María Fernanda', 'F', 2, 1, 'Escolarizada', 1, 'ACT', '2025', true, 1, 1, 'a23050001@tecnm.local', 'A'),
    ('23050002', 'Vega Soto', 'Luis Andrés', 'M', 2, 1, 'Escolarizada', 1, 'ACT', '2025', true, 1, 1, 'a23050002@tecnm.local', 'A'),
    ('23050003', 'Torres Salas', 'Camila', 'F', 2, 1, 'Escolarizada', 1, 'ACT', '2025', true, 1, 1, 'a23050003@tecnm.local', 'A'),
    ('23050004', 'Cruz León', 'Diego Martín', 'M', 2, 1, 'Escolarizada', 1, 'ACT', '2025', true, 1, 1, 'a23050004@tecnm.local', 'A'),
    ('23050005', 'Morales Peña', 'Sofía Alejandra', 'F', 4, 2, 'Escolarizada', 1, 'ACT', '2024', true, 1, 1, 'a23050005@tecnm.local', 'A'),
    ('23050006', 'Ramírez Ortiz', 'Héctor Gabriel', 'M', 4, 2, 'Escolarizada', 1, 'ACT', '2024', true, 2, 1, 'a23050006@tecnm.local', 'A')
ON CONFLICT (matricula) DO NOTHING;

COMMIT;
