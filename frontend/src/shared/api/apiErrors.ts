import type { AxiosError } from 'axios'

export interface ApiFieldError {
  field: string
  message: string
}

export interface NormalizedApiError {
  status: number
  code: string
  message: string
  fieldErrors?: ApiFieldError[]
}

const SENSITIVE_ERROR_PATTERN =
  /(stack\s*trace|exception|at\s+[a-z0-9_.]+\(|bearer\s+[a-z0-9\-_.]+|eyJ[a-zA-Z0-9_-]+\.|npgsql|postgres|select\s+.+\s+from\s+)/i

export function sanitizeServerMessage(raw: string | undefined, fallback: string): string {
  const clean = String(raw ?? '').trim()
  if (!clean || clean.length > 260 || SENSITIVE_ERROR_PATTERN.test(clean)) {
    return fallback
  }
  return clean
}

export function normalizeApiError(error: unknown): NormalizedApiError {
  const axiosErr = error as AxiosError<{
    code?: string
    message?: string
    errors?: ApiFieldError[]
  }>
  const status = axiosErr?.response?.status ?? 0
  const data = axiosErr?.response?.data

  if (status === 401) {
    return {
      status,
      code: data?.code ?? 'UNAUTHORIZED',
      message: 'Tu sesión expiró o no es válida. Inicia sesión nuevamente.',
    }
  }
  if (status === 403) {
    return {
      status,
      code: data?.code ?? 'FORBIDDEN',
      message: sanitizeServerMessage(
        data?.message,
        'No tienes permisos para consultar o modificar este recurso.',
      ),
    }
  }
  if (status === 413) {
    return {
      status,
      code: data?.code ?? 'PAYLOAD_TOO_LARGE',
      message: sanitizeServerMessage(
        data?.message,
        'El archivo excede el tamaño máximo permitido.',
      ),
    }
  }
  if (status === 415) {
    return {
      status,
      code: 'UNSUPPORTED_MEDIA_TYPE',
      message: 'Tipo de archivo no permitido. Usa únicamente formatos válidos.',
    }
  }
  if (status === 409) {
    return {
      status,
      code: data?.code ?? 'CONFLICT',
      message: sanitizeServerMessage(
        data?.message,
        'Conflicto de concurrencia o registro duplicado. Recarga la vista antes de guardar.',
      ),
    }
  }
  if (status === 422) {
    return {
      status,
      code: data?.code ?? 'VALIDATION_ERROR',
      message: sanitizeServerMessage(
        data?.message,
        'Hay campos obligatorios faltantes o con formato inválido. Revisa la captura.',
      ),
      fieldErrors: Array.isArray(data?.errors) ? data.errors : [],
    }
  }
  if (status >= 500) {
    return {
      status,
      code: 'SERVER_ERROR',
      message: 'El servidor presentó un problema temporal. Intenta nuevamente en unos momentos.',
    }
  }
  return {
    status,
    code: data?.code ?? 'UNKNOWN',
    message: sanitizeServerMessage(
      data?.message,
      'No fue posible completar la operación. Intenta nuevamente.',
    ),
  }
}
