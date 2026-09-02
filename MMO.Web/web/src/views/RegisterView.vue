<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ApiError, register } from '../services/api'

const router = useRouter()
const form = reactive({ username: '', password: '', passwordConfirmation: '' })
const fields = ref<Record<string, string>>({})
const error = ref('')
const submitting = ref(false)

async function submit() {
  fields.value = {}
  error.value = ''
  submitting.value = true
  try {
    await register(form.username, form.password, form.passwordConfirmation)
    await router.push({ path: '/login', query: { registered: 'true' } })
  } catch (exception) {
    if (exception instanceof ApiError) {
      error.value = exception.message
      fields.value = exception.fields
    } else {
      error.value = 'Could not create the account.'
    }
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <section class="form-page">
    <form class="form-card" @submit.prevent="submit">
      <div>
        <p class="eyebrow">Join the adventure</p>
        <h1>Create account</h1>
      </div>

      <p v-if="error" class="message error" role="alert">{{ error }}</p>

      <label>
        Username
        <input v-model.trim="form.username" autocomplete="username" maxlength="32" required />
        <span v-if="fields.username" class="field-error">{{ fields.username }}</span>
        <span v-else class="field-help">3 to 32 letters or numbers.</span>
      </label>
      <label>
        Password
        <input
          v-model="form.password"
          type="password"
          autocomplete="new-password"
          minlength="8"
          maxlength="64"
          required
        />
        <span v-if="fields.password" class="field-error">{{ fields.password }}</span>
        <span v-else class="field-help">Use at least 8 characters.</span>
      </label>
      <label>
        Confirm password
        <input
          v-model="form.passwordConfirmation"
          type="password"
          autocomplete="new-password"
          maxlength="64"
          required
        />
        <span v-if="fields.passwordConfirmation" class="field-error">
          {{ fields.passwordConfirmation }}
        </span>
      </label>

      <button class="primary-button full-width" :disabled="submitting" type="submit">
        {{ submitting ? 'Creating...' : 'Create account' }}
      </button>
      <p class="form-footer">Already registered? <RouterLink to="/login">Log in</RouterLink></p>
    </form>
  </section>
</template>
