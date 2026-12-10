-- =============================================================================
-- Migración 24: Catálogos Autónomos (Modo 1 sola BD sin tecnm_main externa)
-- =============================================================================
-- Crea únicamente las 6 tablas de catálogo que consulta MainDbContext dentro de
-- la misma BD de Tutorías cuando el servidor no proporciona una BD escolar
-- externa (MAIN_DB vacío o igual a POSTGRES_DB).
-- Precarga solo periodos académicos y carreras oficiales del TecNM Campus
-- Monclova (sin alumnos ni docentes demo). 100% idempotente.
-- =============================================================================
BEGIN;

CREATE TABLE IF NOT EXISTS periodos (
    periodo_id    integer     NOT NULL,
    periodo       varchar(20) NOT NULL,
    nombre_corto  varchar(20) NOT NULL,
    CONSTRAINT pk_periodos PRIMARY KEY (periodo_id)
);

CREATE TABLE IF NOT EXISTS departamentos (
    cve_depto     integer     NOT NULL,
    departamento  varchar(70) NOT NULL,
    CONSTRAINT pk_departamentos PRIMARY KEY (cve_depto)
);

CREATE TABLE IF NOT EXISTS carreras (
    carrera_id    integer     NOT NULL,
    carrera       varchar(90) NOT NULL,
    nombre_corto  varchar(50) NOT NULL,
    modalidad     varchar(20) NOT NULL DEFAULT 'Escolarizada',
    nivel         varchar(20) NOT NULL DEFAULT 'Licenciatura',
    vigente       boolean     NOT NULL DEFAULT true,
    CONSTRAINT pk_carreras PRIMARY KEY (carrera_id)
);

CREATE TABLE IF NOT EXISTS asignaturas (
    clave_materia  varchar(15)  NOT NULL,
    clave_oficial  varchar(15)  NOT NULL,
    asignatura     varchar(100) NOT NULL,
    nombre_corto   varchar(50)  NULL,
    creditos       integer      NOT NULL DEFAULT 5,
    CONSTRAINT pk_asignaturas PRIMARY KEY (clave_materia)
);

CREATE TABLE IF NOT EXISTS docentes (
    clave         varchar(5)   NOT NULL,
    nombre        varchar(60)  NOT NULL,
    apellidos     varchar(60)  NOT NULL,
    sexo          varchar(1)   NOT NULL DEFAULT 'H',
    correo        varchar(100) NOT NULL,
    tipo          varchar(20)  NULL,
    cve_depto     integer      NULL REFERENCES departamentos (cve_depto),
    total_horas   integer      NULL,
    vigente       boolean      NOT NULL DEFAULT true,
    CONSTRAINT pk_docentes PRIMARY KEY (clave)
);

CREATE TABLE IF NOT EXISTS alumnos (
    matricula         varchar(12) NOT NULL,
    apellidos         varchar(50) NOT NULL,
    nombre            varchar(50) NOT NULL,
    sexo              varchar(1)  NOT NULL DEFAULT 'H',
    semestre          integer     NOT NULL,
    carrera_id        integer     NOT NULL REFERENCES carreras (carrera_id),
    modalidad         varchar(20) NOT NULL DEFAULT 'Escolarizada',
    estatus_id        varchar(3)  NOT NULL DEFAULT 'ACT',
    generacion        varchar(4)  NOT NULL DEFAULT '2026',
    inscrito          boolean     NOT NULL DEFAULT true,
    turno_id          integer     NULL,
    periodo_ingreso   integer     NOT NULL REFERENCES periodos (periodo_id),
    correo            varchar(50) NULL,
    seccion           varchar(2)  NULL,
    CONSTRAINT pk_alumnos PRIMARY KEY (matricula)
);

CREATE INDEX IF NOT EXISTS idx_alumnos_carrera_semestre ON alumnos (carrera_id, semestre);
CREATE INDEX IF NOT EXISTS idx_docentes_depto ON docentes (cve_depto);

-- Periodos académicos institucionales
INSERT INTO periodos (periodo_id, periodo, nombre_corto) VALUES
    (20261, 'Ene-Jun 2026', 'FJ-2026'),
    (20262, 'Ago-Dic 2026', 'AD-2026'),
    (20271, 'Ene-Jun 2027', 'FJ-2027'),
    (20272, 'Ago-Dic 2027', 'AD-2027')
ON CONFLICT (periodo_id) DO NOTHING;

-- Carreras oficiales TecNM Campus Monclova
INSERT INTO carreras (carrera_id, carrera, nombre_corto) VALUES
    (1, 'Ingeniería Informática', 'Informática'),
    (2, 'Ingeniería Industrial', 'Industrial'),
    (3, 'Ingeniería Electrónica', 'Electrónica'),
    (4, 'Ingeniería en Gestión Empresarial', 'Gestión Empresarial'),
    (5, 'Ingeniería en Energías Sustentables', 'Energías Sustentables'),
    (6, 'Ingeniería Mecatrónica', 'Mecatrónica'),
    (7, 'Ingeniería Mecánica', 'Mecánica')
ON CONFLICT (carrera_id) DO NOTHING;

COMMIT;
