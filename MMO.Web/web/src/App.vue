<script setup lang="ts">
import { onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { useAuth } from './services/auth'

const router = useRouter()
const auth = useAuth()

onMounted(auth.initialize)

async function logout() {
  await auth.logout()
  await router.push('/')
}
</script>

<template>
  <div class="site-shell">
    <header class="site-header">
      <RouterLink class="brand" to="/">MMORPG</RouterLink>
      <nav class="site-nav" aria-label="Main navigation">
        <template v-if="auth.account.value">
          <RouterLink to="/account">Account</RouterLink>
          <button class="link-button" type="button" @click="logout">Log out</button>
        </template>
        <template v-else>
          <RouterLink to="/login">Log in</RouterLink>
          <RouterLink class="nav-action" to="/register">Create account</RouterLink>
        </template>
      </nav>
    </header>

    <main class="page-content">
      <RouterView />
    </main>
  </div>
</template>
