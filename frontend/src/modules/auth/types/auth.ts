export type UserRole = 'Admin' | 'User' | 'Reviewer' | 'Pending'

export interface LoginRequest {
  username: string
  password: string
}

export interface UserResponse {
  id: string
  username: string
  email: string
  name: string
  role: UserRole
}
