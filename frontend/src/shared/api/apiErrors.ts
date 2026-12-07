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

const SENSITIVE_SERVER_PATTERNS =
  /(stack\s*trace|exception|npgsql|postgres|select\s+.+\s+from|bearer\s+[a-z0-9\-_.]+|eyJ[a-zA-Z0-9_-]{10,})/i

export function sanitizeServerMessage(raw?: unknown): string | undefined {
  if (typeof raw !== 'string') return undefined
  const trimmed = raw.trim()
  if (!trimmed || trimmed.length > 260 || SENSITIVE_SERVER_PATTERNS.test(trimmed)) {
    return undefined
  }
  return trimmed
}

export function normalizeApiError(error: unknown): NormalizedApiError {
  if (
    error &&
    typeof error === 'object' &&
    'status' in error &&
    'code' in error &&
    'message' in error &&
    !('isAxiosError' in error)
  ) {
    return error as NormalizedApiError
  }

  const axiosErr = error as AxiosError<{
    code?: string
    message?: string
    errors?: ApiFieldError[]
  }>
  const status = axiosErr?.response?.status ?? 0
  const data = axiosErr?.response?.data
  const safeMessage = sanitizeServerMessage(data?.message)

  if (status === 401) {
    return {
      status,
      code: data?.code ?? 'UNAUTHORIZED',
      message: safeMessage ?? 'Tu sesión expiró o no es válida. Inicia sesión nuevamente.',
    }
  }
  if (status === 403) {
    return {
      status,
      code: data?.code ?? 'FORBIDDEN',
      message: safeMessage ?? 'No cuentas con permisos para realizar esta acción.',
    }
  }
  if (status === 413) {
    return {
      status,
      code: 'PAYLOAD_TOO_LARGE',
      message: safeMessage ?? 'El archivo excede el tamaño máximo permitido (5 MB por imagen).',
    }
  }
  if (status === 415) {
    return {
      status,
      code: 'UNSUPPORTED_MEDIA_TYPE',
      message: safeMessage ?? 'Tipo de archivo no permitido. Usa únicamente formatos válidos.',
    }
  }
  if (status === 409) {
    return {
      status,
      code: data?.code ?? 'CONFLICT',
      message:
        safeMessage ??
        'Conflicto de concurrencia o registro duplicado. Recarga la tarea antes de guardar.',
    }
  }
  if (status === 422) {
    return {
      status,
      code: data?.code ?? 'VALIDATION_ERROR',
      message:
        safeMessage ??
        'Hay campos obligatorios faltantes o con formato inválido. Revisa la captura.',
      fieldErrors: Array.isArray(data?.errors) ? data.errors : [],
    }
  }
  if (status >= 500) {
    return {
      status,
      code: data?.code ?? 'SERVER_ERROR',
      message:
        safeMessage ?? 'Ocurrió un problema en el servidor. Intenta nuevamente en unos momentos.',
    }
  }
  return {
    status,
    code: data?.code ?? 'UNKNOWN',
    message: safeMessage ?? 'No fue posible completar la operación. Intenta nuevamente.',
  }
}
