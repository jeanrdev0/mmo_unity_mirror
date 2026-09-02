# MMO.Web

Portal de contas separado dos serviços do jogo.

- `api`: Java 25, Spring Boot, Spring Security e JPA.
- `web`: Vue 3, TypeScript e Vite.
- PostgreSQL: o mesmo banco utilizado pelo Master.

## Funcionalidades

- Cadastro de conta com username único e senha BCrypt.
- Login web com sessão segura em cookie HttpOnly.
- Logout e consulta da conta autenticada.
- Alteração de senha validando a senha atual.
- Proteção CSRF e limites por IP para cadastro e login.

## Executar com Docker

Primeiro, inicie o PostgreSQL e a rede principal na raiz do repositório:

```powershell
docker compose up -d postgres
```

Depois, nesta pasta:

```powershell
docker compose up -d --build
```

O portal fica disponível em `http://localhost:8088`. A API fica limitada ao host
em `http://localhost:8080` para desenvolvimento.

Para acompanhar os logs:

```powershell
docker compose logs -f api web
```

## Desenvolvimento do front-end

Use Node.js 24 LTS:

```powershell
Set-Location web
npm ci
npm run dev
```

O servidor do Vite encaminha `/api` para `http://localhost:8080`.

## Banco e migrations

A API usa `ddl-auto=validate`: ela valida a tabela `accounts`, mas não altera o
banco automaticamente. Por enquanto, as migrations continuam pertencendo ao
Master para evitar dois sistemas modificando o mesmo schema.

Antes de publicar, coloque o portal atrás de HTTPS e configure
`MMO_WEB_COOKIE_SECURE=true`.
