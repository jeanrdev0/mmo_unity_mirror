# MMORPG

## Portal de contas

O projeto separado [`MMO.Web`](MMO.Web/README.md) contém a API pública em Java
25/Spring Boot e o site em Vue 3. Ele oferece cadastro, login web e alteração de
senha usando a mesma tabela de contas do Master.

## Ambiente Docker

O Docker Compose executa PostgreSQL, Master, Gateway, InstanceManager e World.
As Dungeons e outras instâncias são containers temporários criados pelo
InstanceManager a partir da mesma imagem do servidor Unity.

### Preparação

É necessário ter o Docker Desktop em execução e o módulo Linux Dedicated Server
Build Support instalado no Unity Hub. Na raiz do repositório, crie o arquivo
local de configuração:

```powershell
Copy-Item .env.example .env
```

Altere `POSTGRES_PASSWORD` no `.env` se necessário. Em uma VPS, altere também
`MMO_PUBLIC_HOST` para o IP ou domínio público. O `.env` não é versionado.

### Iniciar todo o servidor

O comando abaixo gera a build Linux do Unity, cria as imagens e inicia todos os
containers:

```bat
RebuildService.bat all
```

O Unity Editor deve estar fechado durante a build em batch. Se ele estiver em
outro caminho, configure `UNITY_EDITOR_PATH` antes de executar o script.

Durante o desenvolvimento, reconstrua somente o serviço alterado:

```bat
RebuildService.bat master
RebuildService.bat gateway
RebuildService.bat instance-manager
RebuildService.bat world
```

`world` recompila o Linux Dedicated Server. Para reutilizar a build Unity já
existente, defina `MMO_SKIP_UNITY_BUILD=1`. O alvo `unity` atualiza a imagem
compartilhada e reinicia World e InstanceManager, encerrando as instâncias
dinâmicas antigas.

Antes de iniciar o ambiente completo, encerre os serviços e o World executados
fora do Docker para liberar as mesmas portas. No firewall da VPS, exponha apenas
`MMO_GATEWAY_PORT/TCP`, `MMO_WORLD_PORT/UDP` e a faixa dinâmica
`MMO_INSTANCE_PORT_START`–`MMO_INSTANCE_PORT_END` em UDP. PostgreSQL, Master e
InstanceManager ficam limitados ao host e à rede interna do Compose.

Para acompanhar os containers e logs:

```powershell
docker compose ps
docker compose logs -f master gateway instance-manager world
```

### Somente PostgreSQL para debug local

Os serviços ainda podem ser iniciados pelo Visual Studio. Nesse modo, suba
somente o banco:

### Iniciar o banco

```powershell
docker compose up -d postgres
docker compose ps
```

Para acompanhar os logs:

```powershell
docker compose logs -f postgres
```

Para parar o container sem apagar os dados:

```powershell
docker compose stop postgres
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

## Executar o World fora do Docker

Inicie Master e Gateway normalmente. Execute uma build do Unity em modo World:

```powershell
.\MultiplayerProject\StartWorldServer.bat
```

O processo inicia o Mirror Server na cena `World`, registra o endpoint no Master
e valida os tickets de entrada emitidos após a seleção de personagem. Para um
cliente local, basta iniciar outra build sem `-mode world`.

O script usa `127.0.0.1:7000` para o Master e `127.0.0.1:7777` para o World.
Os valores podem ser alterados antes da execução:

```powershell
$env:MMO_MASTER_HOST = "127.0.0.1"
$env:MMO_MASTER_PORT = "7000"
$env:MMO_WORLD_INSTANCE_ID = "world-1"
$env:MMO_WORLD_ADVERTISED_HOST = "127.0.0.1"
$env:MMO_WORLD_PORT = "7777"
.\MultiplayerProject\StartWorldServer.bat
```

## Instâncias dinâmicas

O fluxo de portal usa o Master para validar a origem do personagem e emitir um
ticket único para o destino. Ao entrar no portal do World, o Master reutiliza
uma Dungeon disponível ou pede ao InstanceManager para iniciar uma. O portal da
Dungeon retorna para o World já registrado; o InstanceManager nunca inicia nem
encerra o World.

Antes do teste, gere uma build de servidor do projeto Unity. Por padrão, o
InstanceManager procura por:

```text
MultiplayerProject\Builds\Windows\Server\MultiplayerProjectServer.exe
```

Se a build estiver em outro local, configure o caminho completo no `.env`:

```text
MMO_INSTANCE_SERVER_EXECUTABLE=C:\caminho\MultiplayerProjectServer.exe
```

Inicie Master, Gateway, InstanceManager e World. Quando o jogador entrar no
portal, a Dungeon será iniciada automaticamente a partir da porta 10000. No modo
Docker, cada Dungeon usa internamente `7777/UDP` e recebe uma porta pública da
faixa `MMO_INSTANCE_PORT_START` a `MMO_INSTANCE_PORT_END`. O endereço anunciado
e o limite de jogadores são definidos por `MMO_PUBLIC_HOST` e
`MMO_INSTANCE_MAX_PLAYERS`.

Cada instância dinâmica encerra o próprio processo quando permanece cinco
minutos sem nenhuma conexão de jogador. O temporizador é reiniciado assim que
um jogador entra. As conexões com o Master e o InstanceManager tentam se
restabelecer automaticamente. Se o InstanceManager permanecer indisponível por
30 segundos, a instância encerra o próprio processo/container; se o registro
voltar antes desse prazo, o watchdog é cancelado. Essa regra não é aplicada ao
World. Ao parar ou recriar normalmente o InstanceManager, ele remove todos os
containers dinâmicos que iniciou. Ao iniciar, também limpa eventuais órfãos
identificados pelas labels do projeto.

O acesso a `/var/run/docker.sock` permite que o InstanceManager crie containers
irmãos sem executar Docker dentro de Docker. Esse socket concede controle amplo
sobre o daemon e deve ser montado apenas no InstanceManager de uma VPS confiável.
