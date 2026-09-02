import { createRouter, createWebHistory } from 'vue-router'
import AccountView from './views/AccountView.vue'
import HomeView from './views/HomeView.vue'
import LoginView from './views/LoginView.vue'
import RegisterView from './views/RegisterView.vue'

export default createRouter({
  history: createWebHistory(),
  routes: [
    { path: '/', component: HomeView },
    { path: '/login', component: LoginView },
    { path: '/register', component: RegisterView },
    { path: '/account', component: AccountView },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})
