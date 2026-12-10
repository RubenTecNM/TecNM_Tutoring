-- =============================================================================
-- BD PRINCIPAL (espejo de desarrollo, SOLO LECTURA desde la API)
-- Motor: PostgreSQL 18 · Base: tecnm_main (separada de la BD de Tutorías)
-- Origen: estructura_tablas.sql / estructura_usuarios_alumnos.sql (SET_MX, SQL Server)
-- Reglas:
--   * snake_case. Sin FK desde/hacia la BD de Tutorías (solo llaves lógicas).
--   * Solo columnas útiles para Tutorías. Excluidos: contraseñas, CURP, RFC, NSS,
--     fotos y datos médicos.
--   * Producción: conectar MainConnection a la BD institucional real (sin datos demo).
-- Idempotente: se puede re-ejecutar manualmente.
-- =============================================================================

SELECT 'CREATE DATABASE tecnm_main'
WHERE NOT EXISTS (SELECT 1 FROM pg_database WHERE datname = 'tecnm_main')\gexec

\connect tecnm_main

BEGIN;

-- 1. Catálogos independientes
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

CREATE TABLE IF NOT EXISTS turnos (
    turno_id  integer     NOT NULL,
    turno     varchar(20) NOT NULL,
    CONSTRAINT pk_turnos PRIMARY KEY (turno_id)
);

CREATE TABLE IF NOT EXISTS estatus (
    estatus_id  varchar(3)  NOT NULL,
    estatus     varchar(40) NOT NULL,
    CONSTRAINT pk_estatus PRIMARY KEY (estatus_id)
);

CREATE TABLE IF NOT EXISTS carreras (
    carrera_id    integer     NOT NULL,
    carrera       varchar(90) NOT NULL,
    nombre_corto  varchar(50) NOT NULL,
    modalidad     varchar(20) NOT NULL,
    nivel         varchar(20) NOT NULL,
    vigente       boolean     NOT NULL DEFAULT true,
    CONSTRAINT pk_carreras PRIMARY KEY (carrera_id)
);

CREATE TABLE IF NOT EXISTS asignaturas (
    clave_materia  varchar(15)  NOT NULL,
    clave_oficial  varchar(15)  NOT NULL,
    asignatura     varchar(100) NOT NULL,
    nombre_corto   varchar(50)  NULL,
    creditos       integer      NOT NULL,
    CONSTRAINT pk_asignaturas PRIMARY KEY (clave_materia)
);

-- 2. Dependientes de carreras
CREATE TABLE IF NOT EXISTS plan_estudios (
    plan_est_id  integer     NOT NULL,
    carrera_id   integer     NOT NULL,
    plan_est     varchar(20) NOT NULL,
    modalidad    varchar(20) NOT NULL,
    vigente      boolean     NOT NULL DEFAULT true,
    CONSTRAINT pk_plan_estudios PRIMARY KEY (plan_est_id, carrera_id),
    CONSTRAINT fk_plan_estudios_carreras FOREIGN KEY (carrera_id) REFERENCES carreras (carrera_id)
);

CREATE TABLE IF NOT EXISTS especialidades (
    especialidad_id  integer      NOT NULL,
    carrera_id       integer      NOT NULL,
    especialidad     varchar(100) NOT NULL,
    vigente          boolean      NOT NULL DEFAULT false,
    CONSTRAINT pk_especialidades PRIMARY KEY (especialidad_id),
    CONSTRAINT fk_especialidades_carreras FOREIGN KEY (carrera_id) REFERENCES carreras (carrera_id)
);

-- 3. Docentes (tutores). Llave lógica desde users.docente_clave y tutoring_*.
CREATE TABLE IF NOT EXISTS docentes (
    clave         varchar(5)   NOT NULL,
    nombre        varchar(60)  NOT NULL,
    apellidos     varchar(60)  NOT NULL,
    sexo          varchar(1)   NOT NULL,
    correo        varchar(100) NOT NULL,
    tipo          varchar(20)  NULL,
    cve_depto     integer      NULL,
    total_horas   integer      NULL,
    vigente       boolean      NOT NULL DEFAULT true,
    CONSTRAINT pk_docentes PRIMARY KEY (clave),
    CONSTRAINT fk_docentes_departamentos FOREIGN KEY (cve_depto) REFERENCES departamentos (cve_depto)
);

-- 4. Alumnos. Llave lógica desde tutoring_referrals.matricula.
CREATE TABLE IF NOT EXISTS alumnos (
    matricula         varchar(12) NOT NULL,
    apellidos         varchar(50) NOT NULL,
    nombre            varchar(50) NOT NULL,
    sexo              varchar(1)  NOT NULL,
    semestre          integer     NOT NULL,
    carrera_id        integer     NOT NULL,
    modalidad         varchar(20) NOT NULL,
    plan_est_id       integer     NOT NULL,
    especialidad_id   integer     NULL,
    estatus_id        varchar(3)  NOT NULL,
    generacion        varchar(4)  NOT NULL,
    inscrito          boolean     NOT NULL DEFAULT false,
    turno_id          integer     NULL,
    periodo_ingreso   integer     NOT NULL,
    correo            varchar(50) NULL,
    seccion           varchar(2)  NULL,
    CONSTRAINT pk_alumnos PRIMARY KEY (matricula),
    CONSTRAINT fk_alumnos_carreras FOREIGN KEY (carrera_id) REFERENCES carreras (carrera_id),
    CONSTRAINT fk_alumnos_plan_estudios FOREIGN KEY (plan_est_id, carrera_id) REFERENCES plan_estudios (plan_est_id, carrera_id),
    CONSTRAINT fk_alumnos_especialidades FOREIGN KEY (especialidad_id) REFERENCES especialidades (especialidad_id),
    CONSTRAINT fk_alumnos_estatus FOREIGN KEY (estatus_id) REFERENCES estatus (estatus_id),
    CONSTRAINT fk_alumnos_turnos FOREIGN KEY (turno_id) REFERENCES turnos (turno_id),
    CONSTRAINT fk_alumnos_periodos FOREIGN KEY (periodo_ingreso) REFERENCES periodos (periodo_id)
);

CREATE INDEX IF NOT EXISTS idx_alumnos_carrera_semestre ON alumnos (carrera_id, semestre);
CREATE INDEX IF NOT EXISTS idx_alumnos_estatus ON alumnos (estatus_id);
CREATE INDEX IF NOT EXISTS idx_docentes_depto ON docentes (cve_depto);

COMMIT;
