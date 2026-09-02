<script setup lang="ts">
import { useAuth } from '../services/auth'

const auth = useAuth()
</script>

<template>
  <section class="hero">
    <p class="eyebrow">A world waiting for you</p>
    <h1>Begin your journey.</h1>
    <p class="hero-copy">
      Create an account, enter the world and write your own story.
    </p>
    <div class="hero-actions">
      <RouterLink v-if="auth.account.value" class="primary-button" to="/account">
        My account
      </RouterLink>
      <template v-else>
        <RouterLink class="primary-button" to="/register">Create account</RouterLink>
        <RouterLink class="secondary-button" to="/login">Log in</RouterLink>
      </template>
    </div>
  </section>
</template>
