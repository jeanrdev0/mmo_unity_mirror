import { readonly, ref } from 'vue'
import type { Account } from '../types'
import * as api from './api'

const account = ref<Account | null>(null)
const initialized = ref(false)
let initialization: Promise<void> | null = null

async function initialize() {
  if (initialized.value) return
  if (!initialization) {
    initialization = (async () => {
      try {
        account.value = await api.getCurrentAccount()
      } catch {
        account.value = null
      } finally {
        initialized.value = true
      }
    })()
  }

  await initialization
}

async function login(username: string, password: string) {
  account.value = await api.login(username, password)
}

async function logout() {
  await api.logout()
  account.value = null
}

export function useAuth() {
  return {
    account: readonly(account),
    initialized: readonly(initialized),
    initialize,
    login,
    logout,
  }
}
