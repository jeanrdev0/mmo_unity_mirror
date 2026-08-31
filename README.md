# MMORPG

## PostgreSQL local

O ambiente de desenvolvimento usa o Docker Compose para executar o PostgreSQL.
Os serviços do MMO podem continuar sendo iniciados pelo Visual Studio para
facilitar o debug.

### Preparação

É necessário ter o Docker Desktop instalado e em execução. Na raiz do
repositório, crie o arquivo local de configuração:

```powershell
Copy-Item .env.example .env
```

Altere `POSTGRES_PASSWORD` no `.env` se necessário. Esse arquivo contém
configurações locais e não é versionado.

### Iniciar o banco

```powershell
docker compose up -d
docker compose ps
```

Para acompanhar os logs:

```powershell
docker compose logs -f postgres
```

Para parar o container sem apagar os dados:

```powershell
docker compose down
```

Para recriar o banco do zero:

```powershell
docker compose down -v
```

> **Atenção:** a opção `-v` remove permanentemente o volume e todos os dados
> locais do PostgreSQL.

### Conexão local

Com os valores de `.env.example`, a string de conexão é:

```text
Host=localhost;Port=5432;Database=mmo;Username=mmo;Password=change-me
```

O Master lê essas variáveis do ambiente ou do arquivo `.env` encontrado na raiz
do repositório. Ao iniciar, ele aplica as migrations pendentes automaticamente.

Para o primeiro teste, o Master cria a conta `admin` com senha `admin` quando ela
ainda não existe. `MMO_SEED_ADMIN_PASSWORD` permite trocar essa senha inicial.
O valor é transformado em bcrypt antes de ser salvo na coluna
`accounts.password`; a senha original nunca é gravada no banco. Esse seed deverá
ser removido ou desabilitado antes de um ambiente público.

Para criar uma nova migration após alterar o modelo do banco:

```powershell
Set-Location MMO.Services
dotnet tool restore
dotnet tool run dotnet-ef migrations add NomeDaMigration --project MasterServer/MasterServer.csproj --startup-project MasterServer/MasterServer.csproj --output-dir Data/Migrations
```
