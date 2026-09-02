<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ApiError } from '../services/api'
import { useAuth } from '../services/auth'

const router = useRouter()
const route = useRoute()
const auth = useAuth()
const form = reactive({ username: '', password: '' })
const error = ref('')
const submitting = ref(false)
const registered = route.query.registered === 'true'

async function submit() {
  error.value = ''
  submitting.value = true
  try {
    await auth.login(form.username, form.password)
    await router.push('/account')
  } catch (exception) {
    error.value = exception instanceof ApiError ? exception.message : 'Could not log in.'
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <section class="form-page">
    <form class="form-card" @submit.prevent="submit">
      <div>
        <p class="eyebrow">Welcome back</p>
        <h1>Log in</h1>
      </div>

      <p v-if="registered" class="message success">Account created. You can log in now.</p>
      <p v-if="error" class="message error" role="alert">{{ error }}</p>

      <label>
        Username
        <input v-model.trim="form.username" autocomplete="username" maxlength="32" required />
      </label>
      <label>
        Password
        <input
          v-model="form.password"
          type="password"
          autocomplete="current-password"
          maxlength="64"
          required
        />
      </label>

      <button class="primary-button full-width" :disabled="submitting" type="submit">
        {{ submitting ? 'Logging in...' : 'Log in' }}
      </button>
      <p class="form-footer">No account? <RouterLink to="/register">Create one</RouterLink></p>
    </form>
  </section>
</template>
