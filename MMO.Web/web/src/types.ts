export interface Account {
  id: number
  username: string
  createdAt: string
}

export interface ApiErrorBody {
  message?: string
  fields?: Record<string, string>
}
