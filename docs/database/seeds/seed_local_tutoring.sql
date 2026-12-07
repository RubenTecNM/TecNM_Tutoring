-- =============================================================================
-- SEMILLA LOCAL DE VERIFICACIÓN — BD tecnm_tutoring (NO MONTAR EN PRODUCCIÓN)
-- Pobla calendarios de ambos periodos (Febrero-Junio y Agosto-Enero),
-- asignaciones de grupo, entregables con payload real para vistas previas,
-- reportes de reprobación y canalizaciones de ejemplo.
-- =============================================================================
BEGIN;

-- 1. Asignaciones de grupo tutorado (1:1 por periodo)
INSERT INTO tutoring_group_assignments (
    id, periodo_id, docente_clave, carrera_id, career_name, semestre, grupo, turno,
    created_by, created_ip
) VALUES
    ('20000000-0000-4000-8000-000000000001', 1, 'D0001', 1, 'Ingeniería Industrial', 2, '2A', 'Matutino', 'admin@tecnm.local', '127.0.0.1'),
    ('20000000-0000-4000-8000-000000000002', 1, 'D0002', 2, 'Ingeniería en Informática', 4, '4A', 'Matutino', 'admin@tecnm.local', '127.0.0.1'),
    ('20000000-0000-4000-8000-000000000003', 2, 'D0001', 1, 'Ingeniería Industrial', 1, '1A', 'Matutino', 'admin@tecnm.local', '127.0.0.1'),
    ('20000000-0000-4000-8000-000000000004', 2, 'D0002', 2, 'Ingeniería en Informática', 3, '3A', 'Matutino', 'admin@tecnm.local', '127.0.0.1')
ON CONFLICT DO NOTHING;

-- 2. Calendario de 5 informes con días asignados por Coordinación (P1 Feb-Jun y P2 Ago-Ene)
INSERT INTO tutoring_delivery_schedules (periodo_id, days_payload, created_by, created_ip) VALUES
    (
        1,
        '{
            "1:PlanTrabajo": 13, "1:DiagnosticoInicial": 13, "1:Anexo14": 20, "1:Anexo15": 20, "1:Anexo19AMensual": 25, "1:ListaAsistencia": 25,
            "2:Anexo14": 20, "2:Anexo15": 20, "2:Anexo19AMensual": 27, "2:IndiceReprobacion": 27, "2:ListaAsistencia": 27,
            "3:Anexo14": 17, "3:Anexo15": 17, "3:Anexo19AMensual": 24, "3:IndiceReprobacion": 24, "3:ListaAsistencia": 24,
            "4:CaracteristicasGrupo": 22, "4:IndiceReprobacionFinal": 22, "4:Anexo19ReporteSemestral": 29, "4:InformeFinalTutores": 29,
            "5:InformeFinalCoordinacion": 19
        }'::jsonb,
        'admin@tecnm.local', '127.0.0.1'
    ),
    (
        2,
        '{
            "1:PlanTrabajo": 11, "1:DiagnosticoInicial": 11, "1:Anexo14": 18, "1:Anexo15": 18, "1:Anexo19AMensual": 25, "1:ListaAsistencia": 25,
            "2:Anexo14": 16, "2:Anexo15": 16, "2:Anexo19AMensual": 23, "2:IndiceReprobacion": 23, "2:ListaAsistencia": 23,
            "3:Anexo14": 13, "3:Anexo15": 13, "3:Anexo19AMensual": 20, "3:IndiceReprobacion": 20, "3:ListaAsistencia": 20,
            "4:CaracteristicasGrupo": 11, "4:IndiceReprobacionFinal": 11, "4:Anexo19ReporteSemestral": 18, "4:InformeFinalTutores": 18,
            "5:InformeFinalCoordinacion": 15
        }'::jsonb,
        'admin@tecnm.local', '127.0.0.1'
    )
ON CONFLICT (periodo_id) DO UPDATE SET
    days_payload = EXCLUDED.days_payload,
    updated_by = 'admin@tecnm.local',
    updated_ip = '127.0.0.1';

-- 3. Entregables de verificación para D0001 en Periodo 1 (Febrero - Junio 2026)
INSERT INTO tutoring_deliverables (
    id, docente_clave, periodo_id, report_type, reporting_month, status, delay_days,
    created_by, created_ip, form_payload
) VALUES
    (
        '30000000-0000-4000-8000-000000000001', 'D0001', 1, 'PlanTrabajo', 2, 'OnTime', 0,
        'usuario@tecnm.local', '127.0.0.1',
        '{
            "career": "Ingeniería Industrial",
            "groupSemester": "2A",
            "shift": "Matutino",
            "tutorName": "Ing. Carlos Alberto Mendoza Gómez",
            "generalObjective": "Acompañar la trayectoria académica del grupo 2A reduciendo índices de reprobación y deserción temprana.",
            "monthlyActivitiesNotes": "Seguimiento quincenal de asistencias, asesorías en Cálculo Integral y canalización preventiva.",
            "sessions": [
                {"sessionNumber": 1, "dateRange": "09-13 Feb 2026", "title": "Encuadre y diagnóstico", "objective": "Identificar factores de riesgo", "strategicActivities": "Aplicación de ficha diagnóstica"},
                {"sessionNumber": 2, "dateRange": "23-27 Feb 2026", "title": "Hábitos de estudio", "objective": "Fortalecer planeación semanal", "strategicActivities": "Taller de organización de tiempo"}
            ]
        }'::jsonb
    ),
    (
        '30000000-0000-4000-8000-000000000002', 'D0001', 1, 'DiagnosticoInicial', 2, 'OnTime', 0,
        'usuario@tecnm.local', '127.0.0.1',
        '{
            "groupName": "2A",
            "shift": "Matutino",
            "reportDate": "2026-02-12",
            "totalReceivedStudents": 34,
            "droppedOutCount": 2,
            "dropoutReasons": "Cambio de residencia y situación económica",
            "approvedCount": 26,
            "failedCount": 6,
            "groupCharacteristics": "Grupo participativo con necesidad de refuerzo en Cálculo Integral y Química."
        }'::jsonb
    ),
    (
        '30000000-0000-4000-8000-000000000003', 'D0001', 1, 'Anexo14', 2, 'OnTime', 0,
        'usuario@tecnm.local', '127.0.0.1',
        '{
            "instituteName": "Instituto Tecnológico Superior de Monclova",
            "career": "Ingeniería Industrial",
            "semester": "2",
            "monthLabel": "Febrero",
            "groupName": "2A",
            "classroom": "B-104",
            "partialEvaluation": "1ra Evaluación",
            "individualSessions": 4,
            "groupSessions": 2,
            "reportDate": "2026-02-19",
            "observations": "Se canalizó a 2 estudiantes a asesoría académica en Cálculo Integral.",
            "subjects": ["Cálculo Integral", "Química", "Estadística Inferencial I", "Desarrollo Sustentable"],
            "students": [
                {"listNumber": 1, "controlNumber": "23050001", "studentName": "María Fernanda Ríos Luna", "incidencesBySubject": [[], [], [], []]},
                {"listNumber": 2, "controlNumber": "23050002", "studentName": "Luis Andrés Vega Soto", "incidencesBySubject": [["R"], [], [], []]}
            ]
        }'::jsonb
    ),
    (
        '30000000-0000-4000-8000-000000000004', 'D0001', 1, 'Anexo19AMensual', 2, 'OnTime', 0,
        'usuario@tecnm.local', '127.0.0.1',
        '{
            "instituteName": "Instituto Tecnológico Superior de Monclova",
            "educationalProgram": "Ingeniería Industrial",
            "groupName": "2A",
            "scheduleHour": "10:00 - 11:00",
            "reportDate": "2026-02-24",
            "deliveryDate": "2026-02-25",
            "observations": "Cumplimiento total en el primer corte del semestre.",
            "students": [
                {"listNumber": 1, "studentName": "María Fernanda Ríos Luna", "groupTutoringCount": 2, "individualTutoringCount": 1, "referredCount": 0, "referredArea": ""},
                {"listNumber": 2, "studentName": "Luis Andrés Vega Soto", "groupTutoringCount": 2, "individualTutoringCount": 2, "referredCount": 1, "referredArea": "AA"}
            ]
        }'::jsonb
    )
ON CONFLICT DO NOTHING;

-- 4. Reportes de reprobación (Métricas) para D0001 (grupo 2A) y D0002 (grupo 4A)
INSERT INTO tutoring_failure_reports (
    id, periodo_id, docente_clave, clave_materia, grupo, reporting_month,
    total_students, failed_students, failure_percentage, failed_units, risk_level,
    preventive_actions, created_by, created_ip
) VALUES
    (
        '40000000-0000-4000-8000-000000000001', 1, 'D0001', 'ACF-0902', '2A', 3,
        32, 11, 34.38, 'I, II', 'High',
        'Asesorías semanales con academia de Ciencias Básicas y seguimiento individual.',
        'usuario@tecnm.local', '127.0.0.1'
    ),
    (
        '40000000-0000-4000-8000-000000000002', 1, 'D0002', 'AED-1026', '4A', 3,
        28, 5, 17.86, 'II', 'Medium',
        'Prácticas guiadas de laboratorio para regularización de unidad II.',
        'usuario2@tecnm.local', '127.0.0.1'
    )
ON CONFLICT DO NOTHING;

-- 5. Canalizaciones de verificación (Referrals)
INSERT INTO tutoring_referrals (
    id, request_id, periodo_id, matricula, tutor_clave, detection_source,
    support_area, referral_reason, observations, status, created_by, created_ip
) VALUES
    (
        '50000000-0000-4000-8000-000000000001', '51000000-0000-4000-8000-000000000001',
        1, '23050002', 'D0001', 'Tutor', 'Academic', 'Academic',
        'Requiere asesoría académica intensiva en Cálculo Integral.', 'Sent',
        'usuario@tecnm.local', '127.0.0.1'
    ),
    (
        '50000000-0000-4000-8000-000000000002', '51000000-0000-4000-8000-000000000002',
        1, '23050003', 'D0001', 'Tutor', 'Psychology', 'Emotional',
        'Estrés académico reportado en entrevista individual.', 'Received',
        'usuario@tecnm.local', '127.0.0.1'
    )
ON CONFLICT DO NOTHING;

COMMIT;
