# Contrato de autenticación local

Fuente canónica para backend y frontend. Cambiar este archivo antes de cambiar código o specs locales.

## Alcance

- Login local contra PostgreSQL.
- Sesión JWT institucional en cookies.
- Consulta de usuario actual.
- Logout idempotente.
- Sin OAuth/OIDC, refresh token, registro ni recuperación de contraseña.

## DTO

```text
LoginRequest
  username: string, requerido, sin espacios externos
  password: string, requerido

UserResponse
  id: UUID
  username: string
  email: string
  name: string
  role: "Admin" | "User" | "Pending"
```

Payload nulo, campo ausente o valor vacío: inválido. Backend recorta espacios externos de `username`. Backend no devuelve entidad de persistencia.

## API

| Método y ruta | Acceso | Entrada | Éxito | Error |
| --- | --- | --- | --- | --- |
| `POST /api/auth/login` | Público | `LoginRequest` JSON | `200 UserResponse` y cookies | `400` payload inválido; `401` credenciales incorrectas o usuario inactivo |
| `GET /api/auth/me` | Protegido | Ninguna | `200 UserResponse` desde claims | `401` token ausente, vencido, alterado o inválido |
| `POST /api/auth/logout` | Público | Ninguna | Siempre `204`; expira ambas cookies | Ninguno por sesión ausente |

Respuesta `401` de login usa mensaje genérico. No confirma si cuenta existe, está inactiva o contraseña falla.

## Sesión

- Duración fija: 8 horas. Sin renovación automática.
- `auth_token`: JWT, `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`.
- `session_exp`: timestamp Unix, no `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`.
- Ambas cookies comparten expiración.
- Logout elimina ambas cookies con misma ruta y opciones compatibles.
- Frontend envía credenciales en cada petición. Nunca lee ni guarda `auth_token`.
- `session_exp` solo mejora UX. Backend conserva autoridad.
- Desarrollo usa HTTPS para conservar `Secure=true`.

## JWT

- Firma: HMAC-SHA256.
- Claims requeridos: `sub`, `username`, `email`, `name`, `role`, `exp`, `iss`, `aud`.
- Claim opcional: `docente_clave` (string, ≤5). Solo se emite si `users.docente_clave` no es `NULL`; si es `NULL`, el claim se omite.
- `docente_clave` identifica internamente al tutor dentro de `tecnm_tutoring` (`users.docente_clave`), vinculándolo con sus asignaciones de grupo, entregables, canalizaciones y métricas.
- `docente_clave` no forma parte de `UserResponse`. Frontend no lo recibe ni lo infiere.
- Service que exige docente y no encuentra el claim: `403`, nunca datos vacíos ambiguos.
- `sub` contiene `UserResponse.id`.
- `role` acepta `Admin`, `Reviewer`, `User` o `Pending` (`ck_users_role`, Migración 30).
  - **`Admin` (Coordinación):** acceso total, administración de padrón, calendario, autorización/firma de entregables y respaldos.
  - **`Reviewer` (Revisor/a Trabajo Social):** consulta entregables y emite verificación ("luz verde" con notas) sin emitir firma.
  - **`User` (Docente/Tutor):** gestión de su grupo (alumnos, hasta 10 asignaturas, firma digital), entregables, canalizaciones y métricas propias.
  - **`Pending`:** usuarios nuevos provenientes de `TecNM_LoginControl` sin registro previo; se crean automáticamente con `role = "Pending"` y `docente_clave = NULL`, y solo pueden consultar `/api/auth/me` y `/api/auth/logout` (redirigidos a `/pending-role` en frontend; `403 Forbidden` en endpoints de dominio).
- **Firma digital en `users` (Migración 30):** columnas `signature_image` (`bytea`, máx. 2 MB), `signature_content_type` (`image/png`, `image/jpeg`, `image/webp`) y `signature_updated_at` para `User` y `Admin` (gestionadas en `/api/tutor-roster/signature`).
- Backend valida firma, emisor, audiencia y expiración en cada ruta protegida.
- `Jwt__SecretKey` vive fuera de Git. API falla al iniciar si falta o tiene menos de 32 bytes UTF-8.

## Autenticación SSO (`TecNM_LoginControl`)

- El login local basado en contraseña (`POST /api/auth/login`) fue retirado.
- El acceso se realiza exclusivamente mediante `GET /auth/remote-login` (flujo de 2 pasos `ticket -> cookie HttpOnly module_state -> code + state -> canje backend-a-backend` contra `TecNM_LoginControl`).
- No existen credenciales ni usuarios demo en scripts ni en código.

## Casos de aceptación

1. Login con payload inválido devuelve `400` y no crea sesión.
2. Login con credenciales incorrectas o usuario inactivo devuelve `401` genérico.
3. Login válido devuelve `200`, `UserResponse` y ambas cookies.
4. `/me` con `auth_token` válido devuelve mismo usuario.
5. `/me` sin token válido devuelve `401`.
6. Logout sin sesión o con sesión devuelve `204` y cookies expiradas.
7. `/me` después de logout devuelve `401`.
8. Frontend redirige a `/login` cuando falta, es inválido o vence `session_exp`.
9. Respuesta `401` protegida limpia estado local y redirige a `/login`.
10. Acciones en cliente y servidor previenen dobles peticiones: interfaz bloquea reentrancia mientras procesa y operaciones mutativas aseguran unicidad de ejecución.
11. Login de `usuario` emite JWT con claim `docente_clave = D0001`; login de `admin` emite JWT sin ese claim.
12. `UserResponse` de `/me` y login nunca incluye `docente_clave`.
