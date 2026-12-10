# Spec Frontend — Módulo `tutor-roster` (`/roster`)

> Interfaz unificada de asignación de tutores (Coordinación) y lista de alumnos por grupo (Tutor) mediante carga Excel y edición controlada durante el primer mes del periodo académico.

## 1. Ruta y Acceso

- Ruta SPA: `/roster` (`name: 'tutor-roster'`, `meta: { requiresAuth: true, roles: ['Admin', 'User'] }`).
- Enlace en menú lateral (`MainLayout`): **Asignación de tutores** (`Admin`) / **Mi grupo y alumnos** (etiqueta común: **Asignación y listas**).
- `Pending` permanece bloqueado en `/pending-role`.

## 2. Vista Coordinación (`role === 'Admin'`)

- Selector de periodo académico + indicador visible de ventana de edición (`Abierta hasta DD/MM/AAAA` o `Solo lectura — periodo de corrección cerrado`).
- Acciones superiores:
  - **Descargar plantilla Excel** (`GET /api/tutor-roster/templates/tutors`).
  - **Cargar Excel de tutores** (`POST /api/tutor-roster/tutors/import`), deshabilitado fuera de ventana o mientras `isSubmitting`.
- Formulario rápido para agregar/editar tutor manualmente (correo institucional, nombre, carrera, turno, grupo, semestre).
- Tabla de tutores asignados con correo, clave docente generada/vinculada, nombre, carrera, semestre, grupo, turno, estado del usuario (`User`/`Admin`/`Pending`) y acciones **Editar** / **Quitar** (revoca acceso regresando a `Pending`).
- Resumen tras importación con conteo de importados/actualizados y lista de advertencias/errores por fila.

## 3. Vista Tutor (`role === 'User'`)

- Selector de periodo + indicador de ventana de edición del primer mes.
- Tarjeta de **Datos de mi grupo** (Carrera, Semestre, Grupo, Turno) precargados y editables durante el primer mes (`PUT /api/tutor-roster/students/group`).
- Acciones de lista de alumnos:
  - **Descargar plantilla Excel** (`GET /api/tutor-roster/templates/students`).
  - **Cargar Excel de alumnos** (`POST /api/tutor-roster/students/import`).
- Formulario rápido para agregar/editar alumno (No. de lista, Matrícula, Nombre completo, Sexo H/M) y tabla de alumnos precargados para formatos/informes con acción **Editar** / **Eliminar**.
- Bloqueo de reentrancia (`isSubmitting`) en todas las mutaciones.
