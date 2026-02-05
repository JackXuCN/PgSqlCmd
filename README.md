# PgSqlCmd

**PostgreSQL Command-Line Tool with Azure AD Authentication Support**

A powerful .NET-based PostgreSQL command-line interface that seamlessly integrates Azure Active Directory (AAD) authentication with traditional PostgreSQL operations. This tool provides a familiar psql-like experience while supporting modern cloud authentication methods.

## Key Features

🔐 **Multi-Modal Authentication**
- **Local Authentication**: Traditional PostgreSQL username/password
- **Azure Managed Identity**: System-assigned and user-assigned identities
- **Service Principal**: Application-based authentication with client secrets
- **AAD User/Password**: Azure AD credentials with password
- **AAD Interactive**: Browser-based MFA with Azure CLI integration

🚀 **Comprehensive Functionality**
- Interactive SQL shell with command history and auto-completion
- Single command execution (`-c, --command`)
- SQL file execution (`-f, --file`)
- Database listing (`-l, --list`)
- Multiple output formats (CSV, HTML, aligned, expanded)
- Connection pooling and token refresh management

🛡️ **Enterprise-Ready Security**
- Automatic token refresh with configurable intervals
- Secure credential handling without hardcoded secrets
- Azure CLI integration for seamless authentication
- JWT token validation and expiration checking

## Quick Start

```bash
# Local authentication
PgSqlCmd.exe --host localhost --database mydb --username postgres --local-password mypass

# Azure AD with Managed Identity
PgSqlCmd.exe --host myserver.postgres.database.azure.com --database mydb --auth-type ManagedIdentity

# Azure AD Interactive (MFA)
PgSqlCmd.exe --host myserver.postgres.database.azure.com --database mydb --aad-username user@domain.com --auth-type AadInteractive

# Execute single command
PgSqlCmd.exe --host localhost --database mydb --command "SELECT version()"

# Interactive mode
PgSqlCmd.exe --host localhost --database mydb
```

## Technical Highlights

- **.NET 8.0** - Modern, high-performance runtime
- **Npgsql** - Native PostgreSQL driver for .NET
- **Azure.Identity** - Official Azure authentication libraries
- **Dependency Injection** - Clean architecture with service registration
- **Async-First Design** - Non-blocking database operations
- **Comprehensive Error Handling** - Detailed error messages and logging

## Perfect For

- **DevOps Teams** - Automating PostgreSQL operations in CI/CD pipelines
- **Database Administrators** - Managing cloud PostgreSQL instances with AAD
- **Developers** - Local development with production-like authentication
- **Security Teams** - Implementing zero-trust database access patterns

## C# API Reference and Usage Examples

### Dependency Injection Setup

```csharp
// Configure services with PostgreSQL AAD authentication
var services = new ServiceCollection();
var options = new PgSqlConnectionOptions
{
    Host = "myserver.postgres.database.azure.com",
    Database = "mydb",
    AuthType = AuthenticationType.ManagedIdentity
};

// Register data source with AAD token refresh
services.AddPgSqlAadDataSource(options);
var serviceProvider = services.BuildServiceProvider();
```

### Basic Database Operations

```csharp
// Get configured data source
var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();

// List all databases
var (databases, columns) = await PgSqlAadHelper.ListDatabasesAsync(dataSource);
foreach (var db in databases)
{
    Console.WriteLine($"Database: {db[0]}");
}

// Execute SELECT query and get results
var (results, columnNames) = await PgSqlAadHelper.ExecuteCommandAsync(
    dataSource, 
    "SELECT id, name FROM users WHERE active = true"
);

// Process results
for (int i = 0; i < results.Count; i++)
{
    var row = results[i];
    Console.WriteLine($"Row {i}: ID={row[0]}, Name={row[1]}");
}

// Execute INSERT/UPDATE/DELETE
int rowsAffected = await PgSqlAadHelper.ExecuteNonQueryAsync(
    connection, 
    "UPDATE users SET last_login = NOW() WHERE id = @id"
);

// Execute scalar query
int userCount = await PgSqlAadHelper.ExecuteScalarAsync<int>(
    connection, 
    "SELECT COUNT(*) FROM users"
);
```

### Advanced Authentication Examples

```csharp
// Service Principal authentication
var spOptions = new PgSqlConnectionOptions
{
    Host = "server.postgres.database.azure.com",
    Database = "appdb",
    AuthType = AuthenticationType.ServicePrincipal,
    SpTenantId = "your-tenant-id",
    SpClientId = "your-app-id", 
    SpClientSecret = "your-app-secret"
};

// AAD Interactive with MFA support
var interactiveOptions = new PgSqlConnectionOptions
{
    Host = "server.postgres.database.azure.com",
    Database = "mydb",
    AuthType = AuthenticationType.AadInteractive,
    AadTenantId = "your-tenant-id",
    AadUsername = "user@domain.com"
};

// Local PostgreSQL authentication
var localOptions = new PgSqlConnectionOptions
{
    Host = "localhost",
    Database = "postgres",
    AuthType = AuthenticationType.Local,
    LocalUsername = "postgres",
    LocalPassword = "password"
};
```

### Connection Testing and Validation

```csharp
// Test connection before operations
bool isConnected = await PgSqlAadHelper.TestConnectionAsync(serviceProvider);
if (isConnected)
{
    Console.WriteLine("Database connection successful");
    
    // Get current user and PostgreSQL version
    await using var conn = await dataSource.OpenConnectionAsync();
    var currentUser = await PgSqlAadHelper.ExecuteScalarAsync<string>(conn, "SELECT current_user");
    var pgVersion = await PgSqlAadHelper.ExecuteScalarAsync<string>(conn, "SELECT version()");
    
    Console.WriteLine($"Connected as: {currentUser}");
    Console.WriteLine($"PostgreSQL version: {pgVersion}");
}
```

### Batch File Execution

```csharp
// Execute multiple SQL commands from string
string sqlBatch = @"
    CREATE TABLE IF NOT EXISTS users (id SERIAL PRIMARY KEY, name VARCHAR(100));
    INSERT INTO users (name) VALUES ('Alice'), ('Bob');
    SELECT COUNT(*) as total_users FROM users;
";

int commandsExecuted = await PgSqlAadHelper.ExecuteFileAsync(dataSource, sqlBatch);
Console.WriteLine($"Successfully executed {commandsExecuted} SQL commands");
```

### Architecture Benefits

1. **Separation of Concerns**: Authentication logic is separated from database operations
2. **Dependency Injection**: Clean architecture with service registration
3. **Async-First Design**: All database operations are asynchronous
4. **Comprehensive Error Handling**: Detailed error messages and validation
5. **Extensible Design**: Easy to add new authentication types or database operations
6. **Testable Components**: Each component can be tested independently
7. **Type Safety**: Strong typing with required properties and validation
8. **Token Management**: Automatic AAD token refresh with configurable intervals
9. **Multi-Modal Authentication**: Supports all major Azure AD authentication methods
10. **Enterprise Ready**: Production-grade error handling and logging

### Performance Considerations

- **Connection Pooling**: Enabled by default for optimal performance
- **Token Caching**: AAD tokens are cached and refreshed automatically
- **Async Operations**: All database operations are non-blocking
- **Resource Management**: Proper disposal of database connections and commands
- **Batch Processing**: Multiple commands can be executed in a single operation

### Security Features

- **No Hardcoded Secrets**: All credentials are passed through secure configuration
- **Token Validation**: JWT tokens are validated for expiration and scope
- **SSL Enforcement**: All connections use SSL/TLS encryption
- **Secure Credential Handling**: Azure.Identity library handles credential management
- **Audit Trail**: Authentication attempts and user verification are logged

## Architecture

The tool is built with a modular architecture separating authentication logic (`PgSqlAadAuth`) from the command-line interface (`PgSqlCmd`), making it easy to extend and maintain. The codebase includes comprehensive SQL examples for AAD principal management and role synchronization.

This repository provides a production-ready solution for organizations transitioning to cloud-native PostgreSQL deployments while maintaining the familiar command-line experience that database professionals expect.

## C# API Documentation

### Core Classes and Methods

#### PgSqlAadHelper Class (`PgSqlAadAuth/PgSqlAadHelper.cs`)

**Primary helper class for PostgreSQL Azure AD authentication and database operations.**

##### Authentication Methods

```csharp
// Register NpgsqlDataSource with dependency injection and AAD token refresh
public static IServiceCollection AddPgSqlAadDataSource(IServiceCollection services, PgSqlConnectionOptions options)

// Get AAD token based on authentication type (ManagedIdentity, ServicePrincipal, etc.)
private static async Task<string> GetAadTokenAsync(PgSqlConnectionOptions options, CancellationToken ct)

// Enhanced AAD Interactive authentication with Azure CLI integration
private static async Task<string> GetAadInteractiveTokenAsync(PgSqlConnectionOptions options, CancellationToken ct)

// Check if Azure CLI is authenticated for the given scope
private static async Task<bool> IsCliAuthenticated(AzureCliCredential credential, TokenRequestContext context)

// Verify if Azure CLI authenticated user matches expected username
private static async Task<bool> IsExpectedUserAsync(string expectedUsername, TokenRequestContext context)
```

##### Database Operation Methods

```csharp
// Execute query and return first column of first row
public static async Task<T?> ExecuteScalarAsync<T>(NpgsqlConnection conn, string sql, CancellationToken ct = default)

// Execute non-query SQL (INSERT/UPDATE/DELETE)
public static async Task<int> ExecuteNonQueryAsync(NpgsqlConnection conn, string sql, CancellationToken ct = default)

// Execute SQL query and return results with column names
public static async Task<(List<object[]> results, string[] columnNames)> ExecuteReaderAsync(NpgsqlConnection conn, string sql)

// List all available databases on the PostgreSQL server
public static async Task<(List<object[]> results, string[] columnNames)> ListDatabasesAsync(NpgsqlDataSource dataSource)

// Execute a single SQL command and return results
public static async Task<(List<object[]> results, string[] columnNames)> ExecuteCommandAsync(NpgsqlDataSource dataSource, string command)

// Execute multiple SQL commands from a string (semicolon-separated)
public static async Task<int> ExecuteFileAsync(NpgsqlDataSource dataSource, string commands)

// Test database connection validity
public static async Task<bool> TestConnectionAsync(IServiceProvider serviceProvider)
```

#### PgSqlConnectionOptions Class (`PgSqlAadAuth/PgSqlConnectionOptions.cs`)

**Configuration model for PostgreSQL connections with Azure AD authentication.**

##### Basic Connection Properties

```csharp
public required string Host { get; set; }           // PostgreSQL host address
public int Port { get; set; } = 5432;               // PostgreSQL port (default: 5432)
public required string Database { get; set; }        // Database name
public required AuthenticationType AuthType { get; set; } // Authentication type
```

##### Authentication-Specific Properties

```csharp
// Local Authentication (AuthType=Local)
public string? LocalUsername { get; set; }         // Local username
public string? LocalPassword { get; set; }           // Local password

// Managed Identity (AuthType=ManagedIdentity)
public string? MsiClientId { get; set; }             // User-assigned MSI client ID

// Service Principal (AuthType=ServicePrincipal)
public string? SpTenantId { get; set; }              // Service principal tenant ID
public string? SpClientId { get; set; }              // Service principal client ID
public string? SpClientSecret { get; set; }          // Service principal client secret

// AAD User/Password (AuthType=AadUserPassword)
public string? AadUsername { get; set; }             // AAD username (email format)
public string? AadPassword { get; set; }             // AAD password
public string? AadTenantId { get; set; }             // AAD tenant ID

// AAD Interactive (AuthType=AadInteractive)
public string? AadUsername { get; set; }             // Expected AAD username
public string? AadTenantId { get; set; }             // AAD tenant ID
```

##### Connection Configuration

```csharp
public int ConnectionTimeout { get; set; } = 15;     // Connection timeout in seconds
public int CommandTimeout { get; set; } = 30;         // Command timeout in seconds
public TimeSpan TokenRefreshInterval { get; set; }     // AAD token refresh interval
public TimeSpan TokenRefreshTimeout { get; set; }    // AAD token refresh timeout
```

##### Methods

```csharp
// Validate connection options based on authentication type
public void Validate()

// Build base PostgreSQL connection string
public string BuildBaseConnectionString()
```

#### AuthenticationType Enum (`PgSqlAadAuth/EnumsAndMarkers.cs`)

**Enumeration of supported authentication types.**

```csharp
public enum AuthenticationType
{
    Local,              // Traditional PostgreSQL username/password
    ManagedIdentity,    // Azure Managed Identity (MSI)
    ServicePrincipal,   // Azure Service Principal
    AadUserPassword,    // Azure AD User/Password (non-MFA)
    AadInteractive      // Azure AD Interactive Browser (supports MFA)
}
```

### Program Class (`PgSqlCmd/Program.cs`)

**Main application entry point and command-line interface.**

#### Core Methods

```csharp
// Main entry point for the PostgreSQL Azure AD authentication command line tool
static async Task<int> Main(string[] args)

// Parse command line arguments into dictionary format
static Dictionary<string, string> ParseArguments(string[] args)

// Build PgSqlConnectionOptions from command line arguments
static PgSqlConnectionOptions BuildConnectionOptions(Dictionary<string, string> arguments)

// Validate connection options for the selected authentication type
static bool ValidateOptions(PgSqlConnectionOptions options)

// Build dependency injection service provider
static ServiceProvider BuildServiceProvider(PgSqlConnectionOptions options)
```

#### Operation Methods

```csharp
// List all available databases on the server
static async Task<int> ListDatabases(Dictionary<string, string> arguments)

// Execute a single SQL command
static async Task<int> ExecuteCommand(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)

// Execute SQL commands from a file
static async Task<int> ExecuteFile(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)

// Start interactive SQL shell session
static async Task<int> InteractiveMode(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)
```

#### Utility Methods

```csharp
// Display application help information
static void ShowHelp(string helpType)

// Display application version
static void ShowVersion()

// Build output format options from command line arguments
static OutputFormatOptions BuildOutputFormatOptions(Dictionary<string, string> arguments)

// Format and display query results
static void FormatAndOutputResults(List<object[]> results, OutputFormatOptions formatOptions, string[] columnNames)

// Parse optional TimeSpan parameter with fallback
static TimeSpan ParseOptionalTimeSpan(Dictionary<string, string> arguments, string paramName, TimeSpan defaultValue)

// Parse optional integer parameter with fallback
static int ParseOptionalInt(Dictionary<string, string> arguments, string paramName, int defaultValue)
```

### Usage Examples

#### Basic Authentication

```csharp
// Local authentication
var options = new PgSqlConnectionOptions
{
    Host = "localhost",
    Database = "mydb",
    AuthType = AuthenticationType.Local,
    LocalUsername = "postgres",
    LocalPassword = "mypass"
};

// Azure AD with Managed Identity
var options = new PgSqlConnectionOptions
{
    Host = "myserver.postgres.database.azure.com",
    Database = "mydb", 
    AuthType = AuthenticationType.ManagedIdentity,
    MsiClientId = "your-client-id" // Optional for user-assigned MSI
};
```

#### Database Operations

```csharp
// Setup dependency injection
var services = new ServiceCollection();
services.AddPgSqlAadDataSource(options);
var serviceProvider = services.BuildServiceProvider();

// Get data source and execute operations
var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();

// List databases
var (databases, columns) = await PgSqlAadHelper.ListDatabasesAsync(dataSource);

// Execute single command
var (results, columnNames) = await PgSqlAadHelper.ExecuteCommandAsync(dataSource, "SELECT * FROM users");

// Execute multiple commands
int executedCount = await PgSqlAadHelper.ExecuteFileAsync(dataSource, "INSERT INTO users VALUES (1); INSERT INTO users VALUES (2);");

// Test connection
bool isConnected = await PgSqlAadHelper.TestConnectionAsync(serviceProvider);
```

### Architecture Benefits

1. **Separation of Concerns**: Authentication logic is separated from database operations
2. **Dependency Injection**: Clean architecture with service registration
3. **Async-First Design**: All database operations are asynchronous
4. **Comprehensive Error Handling**: Detailed error messages and validation
5. **Extensible Design**: Easy to add new authentication types or database operations
6. **Testable Components**: Each component can be tested independently
7. **Type Safety**: Strong typing with required properties and validation

## Azure AD Database Access Configuration

### Prerequisites
- PostgreSQL server with Azure AD authentication enabled
- AAD administrator user configured on the PostgreSQL server
- Connect to the `postgres` database with AAD administrator privileges

### 1. Create AAD Principals

#### Create AAD User or Group
```sql
-- Create AAD principal for a user or group (replace 'SRE' with your AAD group/user UPN)
SELECT * FROM pgaadauth_create_principal('SRE', FALSE, FALSE);
```

#### Create MSI/Service Principal
```sql
-- Create AAD principal for MSI or Service Principal (use Client ID as username)
SELECT * FROM pgaadauth_create_principal('your-client-id', FALSE, FALSE);
```

### 2. Enable Group Synchronization (Optional)
```sql
-- Enable automatic AAD group member synchronization
SET pgaadauth.enable_group_sync = on;

-- Manually trigger group member sync
SELECT * FROM pgaadauth_sync_roles_for_group_members();
```

**Note**: When group sync is enabled, individual AAD users can authenticate with their personal credentials instead of the group identity.

### 3. Grant Database Access

#### Connect to Target Database
```sql
-- Switch to your target database (replace 'mydb' with your database name)
\c mydb
```

#### Basic Access (Connect + Schema Usage)
```sql
-- Grant connect permission to database
GRANT CONNECT ON DATABASE mydb TO "SRE";

-- Grant usage on public schema (replace 'public' with your schema name)
GRANT USAGE ON SCHEMA public TO "SRE";
```

#### Server-Level Read Access
```sql
-- Connect to postgres database first
\c postgres

-- Grant read access to all data (for reporting/analytics users)
GRANT pg_read_all_data TO "SRE";
```

### 4. Verify Principals
```sql
-- List all AAD principals (false = all users, true = admin users only)
SELECT * FROM pgaadauth_list_principals(false);
```

### 5. Revoke Access When No Longer Needed

#### Remove Server-Level Permissions
```sql
-- Revoke read access
REVOKE pg_read_all_data FROM "SRE";
```

#### Remove Database-Level Permissions
```sql
-- Connect to target database
\c mydb

-- Revoke schema and database access
REVOKE USAGE ON SCHEMA public FROM "SRE";
REVOKE CONNECT ON DATABASE mydb FROM "SRE";
```

#### Drop AAD Principal
```sql
-- Drop the AAD principal (run in postgres database)
\c postgres
DROP ROLE IF EXISTS "SRE";

-- Drop individual users created during group sync
DROP ROLE IF EXISTS "user@domain.com";
```

### Authentication Examples

#### AAD Group Member Authentication
```bash
# AAD user who is member of 'SRE' group
PgSqlCmd.exe --host myserver.postgres.database.azure.com --database mydb --aad-username user@domain.com --auth-type AadInteractive
```

#### MSI Authentication
```bash
# Managed Identity (use Client ID if user-assigned)
PgSqlCmd.exe --host myserver.postgres.database.azure.com --database mydb --auth-type ManagedIdentity --msi-client-id your-client-id
```

#### Service Principal Authentication
```bash
# Service Principal (application)
PgSqlCmd.exe --host myserver.postgres.database.azure.com --database mydb --auth-type ServicePrincipal --sp-tenant-id your-tenant-id --sp-client-id your-client-id --sp-client-secret your-client-secret
```

### Important Notes

- **Azure Portal Configuration**: Enable `pgaadauth.enable_group_sync` in Azure Portal Server parameters for automatic group synchronization (syncs every 30 minutes)
- **Authentication Flow**: Individual Entra ID users authenticate with their personal credentials when group sync is enabled
- **Permission Inheritance**: AAD group members inherit permissions granted to the group role
- **Client ID Usage**: For MSI and Service Principals, use the Application (Client) ID as the username in PostgreSQL