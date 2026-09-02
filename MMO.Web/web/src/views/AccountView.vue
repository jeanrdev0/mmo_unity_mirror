<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ApiError, changePassword } from '../services/api'
import { useAuth } from '../services/auth'

const router = useRouter()
const auth = useAuth()
const form = reactive({ currentPassword: '', newPassword: '', passwordConfirmation: '' })
const error = ref('')
const success = ref('')
const submitting = ref(false)

onMounted(async () => {
  await auth.initialize()
  if (!auth.account.value) await router.replace('/login')
})

async function submit() {
  error.value = ''
  success.value = ''
  submitting.value = true
  try {
    await changePassword(form.currentPassword, form.newPassword, form.passwordConfirmation)
    form.currentPassword = ''
    form.newPassword = ''
    form.passwordConfirmation = ''
    success.value = 'Password changed successfully.'
  } catch (exception) {
    error.value = exception instanceof ApiError ? exception.message : 'Could not change the password.'
  } finally {
    submitting.value = false
  }
}
</script>

<template>
  <section v-if="auth.account.value" class="account-layout">
    <aside class="account-summary">
      <p class="eyebrow">Account</p>
      <h1>{{ auth.account.value.username }}</h1>
      <dl>
        <div>
          <dt>Account ID</dt>
          <dd>#{{ auth.account.value.id }}</dd>
        </div>
        <div>
          <dt>Created</dt>
          <dd>{{ new Date(auth.account.value.createdAt).toLocaleDateString() }}</dd>
        </div>
      </dl>
    </aside>

    <form class="form-card" @submit.prevent="submit">
      <div>
        <p class="eyebrow">Security</p>
        <h2>Change password</h2>
      </div>

      <p v-if="error" class="message error" role="alert">{{ error }}</p>
      <p v-if="success" class="message success">{{ success }}</p>

      <label>
        Current password
        <input
          v-model="form.currentPassword"
          type="password"
          autocomplete="current-password"
          maxlength="64"
          required
        />
      </label>
      <label>
        New password
        <input
          v-model="form.newPassword"
          type="password"
          autocomplete="new-password"
          minlength="8"
          maxlength="64"
          required
        />
      </label>
      <label>
        Confirm new password
        <input
          v-model="form.passwordConfirmation"
          type="password"
          autocomplete="new-password"
          maxlength="64"
          required
        />
      </label>

      <button class="primary-button full-width" :disabled="submitting" type="submit">
        {{ submitting ? 'Saving...' : 'Change password' }}
      </button>
    </form>
  </section>
</template>
