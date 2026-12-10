<script setup lang="ts">
import { useRouter } from 'vue-router'
import { UiBasePage, UiButton, UiCard, UiText } from '../../../shared/components'

const router = useRouter()
</script>

<template>
  <UiBasePage title="Acceso denegado" description="No cuentas con permisos para consultar esta sección del módulo de Tutorías.">
    <UiCard>
      <div class="denied-body">
        <UiText variant="body">
          Tu perfil autenticado desde Acceso Institucional no tiene autorización para esta vista. Si requieres acceso, solicita la asignación de rol a Coordinación de Tutorías.
        </UiText>
        <div class="denied-actions">
          <UiButton variant="primary" @click="router.replace({ name: 'compliance-dashboard' })">
            Volver a Cumplimiento
          </UiButton>
        </div>
      </div>
    </UiCard>
  </UiBasePage>
</template>

<style scoped>
.denied-body { display: flex; flex-direction: column; gap: 1rem; }
.denied-actions { display: flex; justify-content: flex-end; }
</style>
