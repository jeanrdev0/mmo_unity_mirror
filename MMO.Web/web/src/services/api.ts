import type { Account, ApiErrorBody } from '../types'

interface CsrfResponse {
  token: string
  headerName: string
}

export class ApiError extends Error {
  readonly status: number
  readonly fields: Record<string, string>

  constructor(status: number, body: ApiErrorBody) {
    super(body.message ?? 'The request could not be completed.')
    this.status = status
    this.fields = body.fields ?? {}
  }
}

let csrf: CsrfResponse | null = null

async function loadCsrf(): Promise<CsrfResponse> {
  const response = await fetch('/api/auth/csrf', { credentials: 'same-origin' })
  if (!response.ok) {
    throw new ApiError(response.status, await readError(response))
  }

  csrf = (await response.json()) as CsrfResponse
  return csrf
}

async function request<T>(path: string, options: RequestInit = {}): Promise<T> {
  const method = (options.method ?? 'GET').toUpperCase()
  const headers = new Headers(options.headers)

  if (!['GET', 'HEAD', 'OPTIONS'].includes(method)) {
    const token = await loadCsrf()
    headers.set(token.headerName, token.token)
  }
  if (options.body) {
    headers.set('Content-Type', 'application/json')
  }

  const response = await fetch(path, {
    ...options,
    headers,
    credentials: 'same-origin',
  })

  if (!response.ok) {
    throw new ApiError(response.status, await readError(response))
  }
  if (response.status === 204) {
    return undefined as T
  }

  return (await response.json()) as T
}

async function readError(response: Response): Promise<ApiErrorBody> {
  try {
    return (await response.json()) as ApiErrorBody
  } catch {
    return { message: 'The server returned an invalid response.' }
  }
}

export function register(username: string, password: string, passwordConfirmation: string) {
  return request<Account>('/api/auth/register', {
    method: 'POST',
    body: JSON.stringify({ username, password, passwordConfirmation }),
  })
}

export function login(username: string, password: string) {
  return request<Account>('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ username, password }),
  })
}

export async function logout() {
  await request<void>('/api/auth/logout', { method: 'POST' })
  csrf = null
}

export function getCurrentAccount() {
  return request<Account>('/api/account/me')
}

export function changePassword(
  currentPassword: string,
  newPassword: string,
  passwordConfirmation: string,
) {
  return request<void>('/api/account/password', {
    method: 'PUT',
    body: JSON.stringify({ currentPassword, newPassword, passwordConfirmation }),
  })
}
