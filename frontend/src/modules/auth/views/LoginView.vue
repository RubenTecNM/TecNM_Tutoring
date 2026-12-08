<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import { UiAlert, UiBrand, UiButton, UiCard, UiPageHeader, UiText, UiToggle } from '../../../shared/components'
import { useTheme } from '../../../shared/composables/useTheme'

const route = useRoute()
const { dark } = useTheme()

const loginControlUrl = (import.meta.env.VITE_LOGIN_CONTROL_URL || '').trim()

const errorMessages: Record<string, string> = {
  invalid_state: 'No se pudo verificar la seguridad de la redirección. Vuelve a seleccionar el módulo desde Acceso Institucional.',
  invalid_code: 'El código temporal venció o ya fue utilizado. Inicia un nuevo acceso desde Acceso Institucional.',
  invalid_request: 'La solicitud de acceso está incompleta o no es válida.',
  inactive_account: 'Tu cuenta institucional se encuentra desactivada en Tutorías. Contacta a Coordinación.',
  module_forbidden: 'No tienes permiso vigente para ingresar al módulo de Tutorías desde Acceso Institucional.',
  invalid_module_credentials: 'El módulo no pudo autenticarse con Acceso Institucional. Contacta al administrador.',
  conflict: 'La autorización cambió simultáneamente. Intenta abrir el módulo nuevamente.',
  exchange_timeout: 'Acceso Institucional tardó demasiado en responder. Inténtalo de nuevo en unos segundos.',
  exchange_failed: 'No fue posible completar la verificación con Acceso Institucional.',
  service_unavailable: 'El acceso institucional (TecNM_LoginControl) aún no está configurado en el servidor.',
}

const errorMessage = computed(() => {
  const code = typeof route.query.error === 'string' ? route.query.error : ''
  if (!code) return ''
  return errorMessages[code] ?? 'No fue posible iniciar sesión. Intenta nuevamente desde Acceso Institucional.'
})

function goToLoginControl(): void {
  if (!loginControlUrl) return
  window.location.assign(loginControlUrl)
}
</script>

<template>
  <div class="login-page">
    <header class="login-header">
      <UiBrand title="TecNM" subtitle="Campus Monclova" />
      <UiToggle v-model="dark" type="switch" label="Modo oscuro" class="theme" />
    </header>
    <main class="login-main">
      <UiCard class="login-card">
        <UiPageHeader
          title="Acceso Institucional — Tutorías"
          description="El inicio de sesión del Sistema de Tutorías se realiza exclusivamente mediante TecNM_LoginControl."
        />
        <div class="login-body">
          <UiAlert v-if="errorMessage" tone="danger" role="alert">
            {{ errorMessage }}
          </UiAlert>
          <UiText variant="body" class="login-note">
            Inicia sesión con tu cuenta institucional en el portal central y selecciona el módulo de Tutorías para ingresar automáticamente.
          </UiText>
          <div v-if="loginControlUrl" class="login-actions">
            <UiButton variant="primary" @click="goToLoginControl">
              Ir al Acceso Institucional TecNM
            </UiButton>
          </div>
          <UiAlert v-else tone="info">
            La URL del portal central (<code>VITE_LOGIN_CONTROL_URL</code>) aún no está configurada en este entorno.
          </UiAlert>
        </div>
      </UiCard>
    </main>
    <footer class="login-footer">
      <UiText variant="body">Tecnológico Nacional de México · Campus Monclova</UiText>
    </footer>
  </div>
</template>

<style scoped>
.login-page { min-height: 100dvh; display: flex; flex-direction: column; }
.login-header { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 16px; padding: 16px 32px; color: var(--color-white); background: var(--color-header-bg); border-bottom: 1px solid var(--color-border); }
.login-header :deep(.brand) { font-size: 20px; font-weight: 700; line-height: 1.25; }
.login-header :deep(.brand-logo) { height: 42px; filter: brightness(0) invert(1); }
.login-header :deep(.brand small) { color: var(--color-white); font-size: 12px; font-weight: 400; margin-top: 2px; }
.login-main { flex: 1; display: grid; place-items: center; padding: 48px 16px; }
.login-card { width: min(100%, 480px); border-top: 4px solid var(--color-accent); }
.login-body { display: flex; flex-direction: column; gap: 16px; margin-top: 12px; }
.login-note { color: var(--color-text-muted); }
.login-actions { display: flex; justify-content: flex-end; }
.login-footer { padding: 24px 16px; text-align: center; background: var(--color-footer-bg); }
.login-footer p { margin: auto; color: var(--color-white); }
</style>
