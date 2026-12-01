-- Datos de demostración. Ejecutar manualmente en tecnm_tutoring después de 07.
-- Conserva las capturas existentes y no registra alumnos en el padrón institucional.
WITH available_month AS (
    SELECT candidate.month
    FROM unnest(ARRAY[5, 4, 3, 2, 6, 1]::smallint[]) WITH ORDINALITY AS candidate(month, priority)
    WHERE NOT EXISTS (
        SELECT 1 FROM tutoring_deliverables
        WHERE docente_clave = 'D0001' AND periodo_id = 1 AND report_type = 'Asistencia'
          AND reporting_month = candidate.month AND is_deleted = false
    )
    ORDER BY candidate.priority
    LIMIT 1
),
roster (list_number, enrollment, student_name) AS (
    VALUES
        (1, 'I26090001', 'María Fernanda Ríos Luna'),
        (2, 'I26090002', 'Luis Andrés Vega Soto'),
        (3, 'I26090003', 'Camila Torres Salas'),
        (4, 'I26090004', 'Diego Martín Cruz León')
),
sheets (sheet_key, sheet_name, rows) AS (
    SELECT 'anexo_14_trayectoria_academica', 'ANEXO 14 Trayectoria Academica',
        jsonb_agg(jsonb_build_object('listNumber', list_number, 'matricula', enrollment,
            'studentName', student_name, 'incidences', '[]'::jsonb, 'notes', '') ORDER BY list_number)
    FROM roster
    UNION ALL
    SELECT 'anexo_19a_mensual_tutor', 'Anexo 19A Mensual del tutor',
        jsonb_agg(jsonb_build_object('listNumber', list_number, 'studentName', student_name,
            'groupCount', '', 'individualCount', '', 'referredCount', '', 'referredArea', '') ORDER BY list_number)
    FROM roster
    UNION ALL
    SELECT 'lista_asistencia', 'LISTA DE ASISTENCIA',
        jsonb_agg(jsonb_build_object('listNumber', list_number, 'matricula', enrollment,
            'studentName', student_name, 's1', false, 's2', false, 's3', false, 's4', false) ORDER BY list_number)
    FROM roster
),
workbook AS (
    SELECT jsonb_build_object('tabs', jsonb_object_agg(sheet_key,
        jsonb_build_object('sheetKey', sheet_key, 'excelSheetName', sheet_name,
            'header', jsonb_build_object('groupName', 'Demo 1A'),
            'signature', jsonb_build_object('confirmed', false), 'rows', rows))) AS payload
    FROM sheets
)
INSERT INTO tutoring_deliverables (
    id, docente_clave, periodo_id, report_type, reporting_month, status,
    created_by, created_ip, form_payload
)
SELECT '68e27a34-fa6a-46ca-b2e7-b31270c8b1d4', 'D0001', 1, 'Asistencia', month, 'Pending',
    'demo-seed@tecnm.local', '127.0.0.1', payload
FROM available_month CROSS JOIN workbook
WHERE EXISTS (
    SELECT 1 FROM users WHERE username = 'usuario' AND docente_clave = 'D0001' AND is_active
)
ON CONFLICT DO NOTHING;
