﻿using Azure.Core;
using Azure.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Data;
using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;

namespace PgSqlAadAuth;

/// <summary>
/// Core helper class for PostgreSQL Azure AD authentication and database operations.
/// Provides comprehensive support for Azure AD authentication methods and common database operations.
/// This class eliminates the need for external PostgreSQL authentication extensions by implementing
/// native Azure AD token-based authentication with automatic token refresh.
/// </summary>
/// <remarks>
/// <para>The helper class supports five authentication methods:</para>
/// <list type="bullet">
/// <item><description><strong>Local Authentication:</strong> Traditional PostgreSQL username/password</description></item>
/// <item><description><strong>Managed Identity:</strong> Azure system-assigned or user-assigned managed identities</description></item>
/// <item><description><strong>Service Principal:</strong> Azure AD application credentials</description></item>
/// <item><description><strong>AAD User/Password:</strong> Azure AD username/password (non-MFA)</description></item>
/// <item><description><strong>AAD Interactive:</strong> Browser-based authentication with MFA support</description></item>
/// </list>
/// <para>All authentication methods include automatic token refresh and comprehensive error handling.</para>
/// </remarks>
/// <example>
/// <code>
/// // Setup dependency injection with AAD authentication
/// var services = new ServiceCollection();
/// var options = new PgSqlConnectionOptions
/// {
///     Host = "myserver.postgres.database.azure.com",
///     Database = "mydb",
///     AuthType = AuthenticationType.ManagedIdentity
/// };
/// 
/// services.AddPgSqlAadDataSource(options);
/// var serviceProvider = services.BuildServiceProvider();
/// 
/// // Use the data source for database operations
/// var dataSource = serviceProvider.GetRequiredService&lt;NpgsqlDataSource&gt;();
/// var (databases, columns) = await PgSqlAadHelper.ListDatabasesAsync(dataSource);
/// </code>
/// </example>
public static class PgSqlAadHelper
{
    /// <summary>
    /// Fixed Azure AD scope for PostgreSQL authentication tokens.
    /// This scope is required for all Azure AD authentication requests to PostgreSQL servers.
    /// </summary>
    /// <remarks>
    /// The scope "https://ossrdbms-aad.database.windows.net/.default" is the standard OAuth 2.0 scope
    /// for Azure Database for PostgreSQL - Flexible Server and Single Server authentication.
    /// This scope requests the default permissions for PostgreSQL database access.
    /// </remarks>
    private static readonly string[] _postgresAadScope = ["https://ossrdbms-aad.database.windows.net/.default"];

    /// <summary>
    /// Fixed public client ID for AAD UsernamePasswordCredential authentication.
    /// This is the well-known client ID for Azure CLI applications, required by Azure.Identity 1.12.0+.
    /// </summary>
    /// <remarks>
    /// The client ID "04b07795-8ddb-461a-bbee-02f9e1bf7b46" is the standard public client ID
    /// used by Azure CLI and other Microsoft tools for username/password authentication flows.
    /// This allows the application to authenticate using AAD user credentials without MFA.
    /// </remarks>
    private const string _aadPublicClientId = "04b07795-8ddb-461a-bbee-02f9e1bf7b46";

    /// <summary>
    /// Registers NpgsqlDataSource with dependency injection container and configures Azure AD authentication.
    /// This method eliminates the need for external PostgreSQL authentication extensions by implementing
    /// native Azure AD token-based authentication with automatic token refresh.
    /// </summary>
    /// <param name="services">The dependency injection service collection to configure.</param>
    /// <param name="options">PostgreSQL connection and authentication configuration options.</param>
    /// <returns>The updated service collection for method chaining.</returns>
    /// <remarks>
    /// <para>This method performs the following configurations:</para>
    /// <list type="number">
    /// <item><description>Validates the provided connection options</description></item>
    /// <item><description>Builds the base PostgreSQL connection string</description></item>
    /// <item><description>Registers NpgsqlDataSource as a singleton service</description></item>
    /// <item><description>Configures periodic password provider for AAD authentication</description></item>
    /// <item><description>Sets up automatic token refresh with configurable intervals</description></item>
    /// </list>
    /// <para>For local authentication, no token refresh is configured.</para>
    /// <para>For AAD authentication types, automatic token refresh is enabled with the specified intervals.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var services = new ServiceCollection();
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "myserver.postgres.database.azure.com",
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.ManagedIdentity,
    ///     MsiClientId = "your-client-id" // Optional for user-assigned MSI
    /// };
    /// 
    /// services.AddPgSqlAadDataSource(options);
    /// var serviceProvider = services.BuildServiceProvider();
    /// var dataSource = serviceProvider.GetRequiredService&lt;NpgsqlDataSource&gt;();
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when options parameter is null.</exception>
    /// <exception cref="ArgumentException">Thrown when options validation fails.</exception>
    public static IServiceCollection AddPgSqlAadDataSource(
        this IServiceCollection services,
        PgSqlConnectionOptions options)
    {
        options.Validate();
        var baseConnStr = options.BuildBaseConnectionString();

        // Register NpgsqlDataSource as singleton (manual registration, no extension package)
        services.AddSingleton<NpgsqlDataSource>(sp =>
        {
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(baseConnStr);

            // Only add periodic password provider for AAD auth (skip for local auth)
            if (options.AuthType != AuthenticationType.Local)
            {
                dataSourceBuilder.UsePeriodicPasswordProvider(
                    async (_, ct) => await GetAadTokenAsync(options, ct),
                    options.TokenRefreshInterval,
                    options.TokenRefreshTimeout);
            }

            return dataSourceBuilder.Build();
        });

        return services;
    }

    /// <summary>
    /// Enhanced AAD Interactive authentication with Azure CLI integration and automatic login triggering.
    /// Implements a multi-step authentication process that prioritizes Azure CLI authentication
    /// and falls back to interactive browser authentication when necessary.
    /// </summary>
    /// <param name="options">PostgreSQL connection options containing AAD configuration.</param>
    /// <param name="ct">Cancellation token for the authentication operation.</param>
    /// <returns>Valid Azure AD access token for PostgreSQL authentication.</returns>
    /// <remarks>
    /// <para>Authentication flow:</para>
    /// <list type="number">
    /// <item><description>Check if Azure CLI is authenticated and verify user matches expected username</description></item>
    /// <item><description>If CLI user doesn't match, attempt to trigger 'az login' for the correct tenant</description></item>
    /// <item><description>After login attempt, verify user identity again</description></item>
    /// <item><description>If CLI authentication fails, fall back to interactive browser authentication</description></item>
    /// </list>
    /// <para>This method provides seamless user experience by leveraging existing Azure CLI sessions when available.</para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">Thrown when token acquisition fails or token is expired.</exception>
    /// <example>
    /// <code>
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     AuthType = AuthenticationType.AadInteractive,
    ///     AadTenantId = "your-tenant-id",
    ///     AadUsername = "user@domain.com"
    /// };
    /// string token = await GetAadInteractiveTokenAsync(options, CancellationToken.None);
    /// </code>
    /// </example>
    private static async Task<string> GetAadInteractiveTokenAsync(
        PgSqlConnectionOptions options,
        CancellationToken ct)
    {
        // Define the PostgreSQL scope for token request
        var postgresScope = new TokenRequestContext(_postgresAadScope);
        
        Console.WriteLine("AAD Interactive authentication: Checking for Azure CLI session...");
        
        // Step 1: Check if Azure CLI is authenticated and verify user matches
        var cliCredential = new AzureCliCredential();
        if (await IsCliAuthenticated(cliCredential, postgresScope))
        {
            Console.WriteLine("Azure CLI authenticated - verifying user identity...");
            
            // Verify the authenticated user matches the expected username
            if (await IsExpectedUserAsync(options.AadUsername!, postgresScope))
            {
                Console.WriteLine($"Azure CLI user matches expected user: {options.AadUsername}");
                var token = await cliCredential.GetTokenAsync(postgresScope, ct);
                return token.Token;
            }
            else
            {
                Console.WriteLine($"Azure CLI user does not match expected user: {options.AadUsername}");
                Console.WriteLine("Proceeding to Azure CLI login to switch user...");
            }
        }
        
        // Step 2: Try to trigger az login
        Console.WriteLine("Azure CLI not authenticated - attempting to trigger 'az login'...");
        
        try
        {
            Console.WriteLine("Launching Azure CLI login process...");
            var process = Process.Start(          
            new ProcessStartInfo
                    {
                        FileName = "az",
                        Arguments = $"login --tenant {options.AadTenantId} --allow-no-subscriptions",
                        UseShellExecute = true,
                        CreateNoWindow = false
                    }
            );
            
            if (process != null)
            {
                Console.WriteLine("Waiting for Azure CLI login to complete...");
                process.WaitForExit();
                
                // Step 3: Check again after login attempt and verify user
                if (await IsCliAuthenticated(cliCredential, postgresScope))
                {
                    if (await IsExpectedUserAsync(options.AadUsername!, postgresScope))
                    {
                        Console.WriteLine("Azure CLI login successful - user verified");
                        var token = await cliCredential.GetTokenAsync(postgresScope, ct);
                        return token.Token;
                    }
                    else
                    {
                        Console.WriteLine($"Azure CLI login completed but user doesn't match expected: {options.AadUsername}");
                        Console.WriteLine("User may need to login with the correct account");
                    }
                }
                else
                {
                    Console.WriteLine("Azure CLI login may not have completed successfully");
                }
            }
            else
            {
                Console.WriteLine("Could not start Azure CLI login process");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Azure CLI login failed: {ex.Message}");
            Console.WriteLine("Azure CLI may not be installed or accessible");
        }
        
        // Step 4: Final fallback to Interactive Browser
        Console.WriteLine("Falling back to Interactive Browser authentication...");
        Console.WriteLine("Please complete the authentication in the browser window...");
        Console.WriteLine($"This may take up to {options.ConnectionTimeout} seconds...");
        
        var browserCredential = new InteractiveBrowserCredential(
            new InteractiveBrowserCredentialOptions
            {
                TenantId = options.AadTenantId!,
                DisableAutomaticAuthentication = false,
            });
        
        var browserToken = await browserCredential.GetTokenAsync(postgresScope, ct);
        return browserToken.Token;
    }

    /// <summary>
    /// Verifies that the Azure CLI authenticated user matches the expected username by parsing the JWT token.
    /// Extracts user identity claims from the Azure AD token and performs case-insensitive comparison.
    /// </summary>
    /// <param name="expectedUsername">The expected Azure AD username (UPN) to match against.</param>
    /// <param name="context">Token request context containing the Azure AD scope for PostgreSQL.</param>
    /// <returns>True if the CLI authenticated user matches the expected username, false otherwise.</returns>
    /// <remarks>
    /// <para>Token claim extraction process:</para>
    /// <list type="number">
    /// <item><description>Acquires token using AzureCliCredential</description></item>
    /// <item><description>Parses JWT token using JwtSecurityTokenHandler</description></item>
    /// <item><description>Extracts user identity from multiple possible claim types:</description></item>
    /// </list>
    /// <list type="bullet">
    /// <item><description><strong>upn:</strong> User Principal Name claim</description></item>
    /// <item><description><strong>unique_name:</strong> Unique name claim</description></item>
    /// <item><description><strong>preferred_username:</strong> Preferred username claim</description></item>
    /// </list>
    /// <para>Performs case-insensitive comparison of usernames and provides detailed logging for troubleshooting.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var postgresScope = new TokenRequestContext(new[] { "https://ossrdbms-aad.database.windows.net/.default" });
    /// bool isCorrectUser = await IsExpectedUserAsync("user@domain.com", postgresScope);
    /// if (isCorrectUser)
    /// {
    ///     Console.WriteLine("Azure CLI user matches expected user");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="AuthenticationFailedException">Thrown when Azure CLI authentication fails.</exception>
    private static async Task<bool> IsExpectedUserAsync(string expectedUsername, TokenRequestContext context)
    {
        try
        {
            var credential = new AzureCliCredential();
            var token = await credential.GetTokenAsync(context);

            // Parse the JWT token to extract user identity
            var handler = new JwtSecurityTokenHandler();
            var jsonToken = handler.ReadToken(token.Token) as JwtSecurityToken;

            // Extract the user identity (UPN or unique_name)
            var currentAzureUser = jsonToken?.Claims.FirstOrDefault(c => 
                c.Type.Equals("upn", StringComparison.OrdinalIgnoreCase) || 
                c.Type.Equals("unique_name", StringComparison.OrdinalIgnoreCase) ||
                c.Type.Equals("preferred_username", StringComparison.OrdinalIgnoreCase))?.Value;

            if (string.IsNullOrEmpty(currentAzureUser))
            {
                Console.WriteLine("Could not extract user identity from Azure CLI token");
                return false;
            }

            Console.WriteLine($"Azure CLI authenticated user: {currentAzureUser}");
            Console.WriteLine($"Expected user: {expectedUsername}");

            // Compare users (case-insensitive)
            bool matches = string.Equals(currentAzureUser, expectedUsername, StringComparison.OrdinalIgnoreCase);
            
            if (!matches)
            {
                Console.WriteLine($"User mismatch: CLI user '{currentAzureUser}' != expected user '{expectedUsername}'");
            }
            else
            {
                Console.WriteLine($"User match confirmed: {currentAzureUser}");
            }

            return matches;
        }
        catch (AuthenticationFailedException)
        {
            Console.WriteLine("Azure CLI not authenticated");
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error verifying Azure CLI user: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Tests if Azure CLI is currently authenticated and can acquire tokens for the specified scope.
    /// Performs a lightweight token acquisition test without user interaction.
    /// </summary>
    /// <param name="credential">Azure CLI credential instance to test.</param>
    /// <param name="context">Token request context containing the required Azure AD scope.</param>
    /// <returns>True if Azure CLI can successfully acquire tokens, false otherwise.</returns>
    /// <remarks>
    /// <para>Authentication test process:</para>
    /// <list type="bullet">
    /// <item><description>Attempts to acquire token using Azure CLI credential</description></item>
    /// <item><description>Catches AuthenticationFailedException for unauthenticated scenarios</description></item>
    /// <item><description>Handles other exceptions and logs diagnostic information</description></item>
    /// </list>
    /// <para>This method is used to determine if Azure CLI login is required before attempting interactive authentication.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var postgresScope = new TokenRequestContext(new[] { "https://ossrdbms-aad.database.windows.net/.default" });
    /// var cliCredential = new AzureCliCredential();
    /// 
    /// if (await IsCliAuthenticated(cliCredential, postgresScope))
    /// {
    ///     Console.WriteLine("Azure CLI is authenticated");
    ///     var token = await cliCredential.GetTokenAsync(postgresScope);
    /// }
    /// else
    /// {
    ///     Console.WriteLine("Azure CLI requires authentication");
    /// }
    /// </code>
    /// </example>
    private static async Task<bool> IsCliAuthenticated(AzureCliCredential credential, TokenRequestContext context)
    {
        try
        {
            await credential.GetTokenAsync(context);
            return true;
        }
        catch (AuthenticationFailedException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Azure CLI check failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Acquires Azure AD access token for PostgreSQL authentication based on the configured authentication type.
    /// Supports all authentication methods and includes token validation with expiration checking.
    /// </summary>
    /// <param name="options">PostgreSQL connection options containing authentication configuration.</param>
    /// <param name="ct">Cancellation token for the token acquisition operation.</param>
    /// <returns>Valid Azure AD access token for PostgreSQL authentication scope.</returns>
    /// <remarks>
    /// <para>Authentication method mapping:</para>
    /// <list type="table">
    /// <item><term><strong>ManagedIdentity</strong></term><description>Uses ManagedIdentityCredential (system or user-assigned)</description></item>
    /// <item><term><strong>ServicePrincipal</strong></term><description>Uses ClientSecretCredential with tenant, client ID, and secret</description></item>
    /// <item><term><strong>AadUserPassword</strong></term><description>Uses UsernamePasswordCredential (non-MFA)</description></item>
    /// <item><term><strong>AadInteractive</strong></term><description>Uses enhanced interactive authentication with CLI fallback</description></item>
    /// </list>
    /// <para>Token validation includes 1-minute expiration buffer to ensure tokens remain valid during connection establishment.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     AuthType = AuthenticationType.ManagedIdentity,
    ///     MsiClientId = "your-client-id" // Optional for user-assigned MSI
    /// };
    /// 
    /// string token = await GetAadTokenAsync(options, CancellationToken.None);
    /// Console.WriteLine($"Acquired AAD token: {token.Substring(0, 20)}...");
    /// </code>
    /// </example>
    /// <exception cref="InvalidOperationException">
    /// Thrown when token acquisition fails, token is expired, or authentication type is unsupported.
    /// </exception>
    private static async Task<string> GetAadTokenAsync(
        PgSqlConnectionOptions options,
        CancellationToken ct)
    {
        // Handle AAD Interactive with enhanced Azure CLI support
        if (options.AuthType == AuthenticationType.AadInteractive)
        {
            return await GetAadInteractiveTokenAsync(options, ct);
        }

        // Handle other authentication types
        TokenCredential credential = options.AuthType switch
        {
            // Managed Identity (System/User-Assigned)
            AuthenticationType.ManagedIdentity => string.IsNullOrWhiteSpace(options.MsiClientId)
                ? new ManagedIdentityCredential()
                : new ManagedIdentityCredential(options.MsiClientId),

            // Service Principal
            AuthenticationType.ServicePrincipal => new ClientSecretCredential(
                options.SpTenantId!,
                options.SpClientId!,
                options.SpClientSecret!),

            // AAD User/Password (fixed CS1729: added public client ID parameter)
            AuthenticationType.AadUserPassword => new UsernamePasswordCredential(
                options.AadUsername!,
                options.AadPassword!,
                options.AadTenantId!,
                _aadPublicClientId),

            // AAD Interactive with Azure CLI check first, then browser fallback
            AuthenticationType.AadInteractive => new ChainedTokenCredential(
                new AzureCliCredential(),
                new InteractiveBrowserCredential(
                    new InteractiveBrowserCredentialOptions
                    {
                        TenantId = options.AadTenantId!,
                        // This will open the default system browser for MFA
                        // Disable automatic authentication to show user feedback
                        DisableAutomaticAuthentication = false,
                    })),

            // Should never reach here (validated in Validate())
            _ => throw new InvalidOperationException($"Unsupported AAD authentication type: {options.AuthType}")
        };

        try
        {
            var tokenContext = new TokenRequestContext(_postgresAadScope);
            AccessToken token = await credential.GetTokenAsync(tokenContext, ct);

            // Validate token expiration (1-minute buffer)
            if (token.ExpiresOn < DateTimeOffset.UtcNow.AddMinutes(1))
            {
                throw new InvalidOperationException("AAD token is expired or will expire soon (remaining time < 1 minute)");
            }
            return token.Token;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to fetch AAD token: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Tests database connection validity and authentication status by executing a comprehensive connection test.
    /// Validates both the connection establishment and authentication token acquisition for AAD authentication methods.
    /// </summary>
    /// <param name="serviceProvider">Configured dependency injection service provider containing registered NpgsqlDataSource.</param>
    /// <returns>True if database connection and authentication are successful, false if any step fails.</returns>
    /// <remarks>
    /// <para>Comprehensive test process:</para>
    /// <list type="number">
    /// <item><description>Retrieves NpgsqlDataSource from the service provider</description></item>
    /// <item><description>Opens a database connection (triggers authentication for AAD methods)</description></item>
    /// <item><description>Validates connection state is Open</description></item>
    /// <item><description>Executes diagnostic query: SELECT current_user, version()</description></item>
    /// <item><description>Verifies query execution and result retrieval</description></item>
    /// </list>
    /// <para>This method is particularly useful for:</para>
    /// <list type="bullet">
    /// <item><description>Application startup validation</description></item>
    /// <item><description>Authentication testing after configuration changes</description></item>
    /// <item><description>Health check endpoints for monitoring</description></item>
    /// <item><description>Credential validation for AAD authentication methods</description></item>
    /// <item><description>Connection pool validation</description></item>
    /// </list>
    /// <para>Provides detailed console output for troubleshooting authentication issues.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Setup dependency injection
    /// var services = new ServiceCollection();
    /// services.AddPgSqlAadDataSource(options);
    /// var serviceProvider = services.BuildServiceProvider();
    /// 
    /// // Test connection before operations
    /// bool isConnected = await PgSqlAadHelper.TestConnectionAsync(serviceProvider);
    /// if (isConnected)
    /// {
    ///     Console.WriteLine("✓ Database connection successful");
    ///     
    ///     // Get connection details for logging
    ///     var dataSource = serviceProvider.GetRequiredService&lt;NpgsqlDataSource&gt;();
    ///     await using var conn = await dataSource.OpenConnectionAsync();
    ///     var currentUser = await PgSqlAadHelper.ExecuteScalarAsync&lt;string&gt;(conn, "SELECT current_user");
    ///     var pgVersion = await PgSqlAadHelper.ExecuteScalarAsync&lt;string&gt;(conn, "SELECT version()");
    ///     
    ///     Console.WriteLine($"✓ Connected as: {currentUser}");
    ///     Console.WriteLine($"✓ PostgreSQL version: {pgVersion}");
    /// }
    /// else
    /// {
    ///     Console.WriteLine("✗ Database connection failed");
    ///     Console.WriteLine("Check configuration, credentials, and network connectivity");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when serviceProvider is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when NpgsqlDataSource is not registered in service provider.</exception>
    /// <exception cref="NpgsqlException">Thrown when database connection or query execution fails.</exception>
    public static async Task<bool> TestConnectionAsync(IServiceProvider serviceProvider)
    {
        try
        {
            var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
            await using var conn = await dataSource.OpenConnectionAsync();

            if (conn.State != ConnectionState.Open)
                await conn.OpenAsync();

            // Verify current authenticated user
            await using var cmd = new NpgsqlCommand("SELECT current_user, version()", conn);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                var currentUser = reader.GetString(0);
                var pgVersion = reader.GetString(1);
                
                return true;
            }

           
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Test connection failed: {ex.Message}");
            return false;
        }
    }

    #region Common SQL Operations (Async-First)
    /// <summary>
    /// Executes a SQL query that returns a single scalar value (first column of first row).
    /// Commonly used for COUNT, MAX, MIN, SUM, and other aggregate functions.
    /// </summary>
    /// <typeparam name="T">The type to convert the result to.</typeparam>
    /// <param name="conn">Active PostgreSQL database connection.</param>
    /// <param name="sql">SQL query to execute.</param>
    /// <param name="ct">Cancellation token for the operation.</param>
    /// <returns>The scalar value converted to type T, or default(T) if result is null.</returns>
    /// <remarks>
    /// <para>Common use cases:</para>
    /// <list type="bullet">
    /// <item><description>COUNT queries: <c>SELECT COUNT(*) FROM users</c></description></item>
    /// <item><description>Aggregate functions: <c>SELECT MAX(created_date) FROM orders</c></description></item>
    /// <item><description>Single value lookups: <c>SELECT name FROM users WHERE id = @id</c></description></item>
    /// <item><description>Existence checks: <c>SELECT 1 FROM users WHERE email = @email</c></description></item>
    /// </list>
    /// <para>Automatically handles DBNull values by returning default(T).</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// int userCount = await PgSqlAadHelper.ExecuteScalarAsync&lt;int&gt;(connection, "SELECT COUNT(*) FROM users");
    /// DateTime? lastLogin = await PgSqlAadHelper.ExecuteScalarAsync&lt;DateTime?&gt;(connection, "SELECT last_login FROM users WHERE id = @id");
    /// bool userExists = await PgSqlAadHelper.ExecuteScalarAsync&lt;bool&gt;(connection, "SELECT EXISTS(SELECT 1 FROM users WHERE email = @email)");
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when conn or sql is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when connection is not open and cannot be opened.</exception>
    public static async Task<T?> ExecuteScalarAsync<T>(
        NpgsqlConnection conn,
        string sql,
        CancellationToken ct = default)
    {
        if (conn == null) throw new ArgumentNullException(nameof(conn));
        if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));

        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(sql, conn);
        var result = await cmd.ExecuteScalarAsync(ct);
        return result is null ? default : (T)Convert.ChangeType(result, typeof(T));
    }

    /// <summary>
    /// Executes a SQL command that does not return results (INSERT, UPDATE, DELETE, DDL statements).
    /// Returns the number of rows affected by the command.
    /// </summary>
    /// <param name="conn">Active PostgreSQL database connection.</param>
    /// <param name="sql">SQL command to execute (INSERT, UPDATE, DELETE, CREATE, ALTER, etc.).</param>
    /// <param name="ct">Cancellation token for the operation.</param>
    /// <returns>Number of rows affected by the command.</returns>
    /// <remarks>
    /// <para>Common use cases:</para>
    /// <list type="bullet">
    /// <item><description>Data modification: INSERT, UPDATE, DELETE statements</description></item>
    /// <item><description>Schema changes: CREATE TABLE, ALTER TABLE, DROP TABLE</description></item>
    /// <item><description>Index operations: CREATE INDEX, DROP INDEX</description></item>
    /// <item><description>Data definition: CREATE SCHEMA, CREATE FUNCTION</description></item>
    /// <item><description>Permission changes: GRANT, REVOKE statements</description></item>
    /// </list>
    /// <para>Returns -1 for statements that don't affect rows (like DDL statements).</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Insert new record
    /// int rowsInserted = await PgSqlAadHelper.ExecuteNonQueryAsync(connection, 
    ///     "INSERT INTO users (name, email) VALUES ('John', 'john@example.com')");
    /// 
    /// // Update existing records
    /// int rowsUpdated = await PgSqlAadHelper.ExecuteNonQueryAsync(connection,
    ///     "UPDATE users SET last_login = NOW() WHERE email = @email");
    /// 
    /// // Delete records
    /// int rowsDeleted = await PgSqlAadHelper.ExecuteNonQueryAsync(connection,
    ///     "DELETE FROM sessions WHERE expires_at &lt; NOW()");
    /// 
    /// // Create table
    /// await PgSqlAadHelper.ExecuteNonQueryAsync(connection,
    ///     "CREATE TABLE IF NOT EXISTS logs (id SERIAL PRIMARY KEY, message TEXT)");
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when conn or sql is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when connection is not open and cannot be opened.</exception>
    /// <exception cref="NpgsqlException">Thrown when SQL execution fails.</exception>
    public static async Task<int> ExecuteNonQueryAsync(
        NpgsqlConnection conn,
        string sql,
        CancellationToken ct = default)
    {
        if (conn == null) throw new ArgumentNullException(nameof(conn));
        if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentNullException(nameof(sql));

        if (conn.State != ConnectionState.Open)
            await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(sql, conn);
        return await cmd.ExecuteNonQueryAsync(ct);
    }
    /// <summary>
    /// Executes a SQL query and returns all results as a list of object arrays with column names.
    /// Provides low-level access to query results for maximum flexibility in result processing.
    /// </summary>
    /// <param name="conn">Active PostgreSQL database connection.</param>
    /// <param name="sql">SQL SELECT query to execute.</param>
    /// <returns>Tuple containing list of result rows and array of column names.</returns>
    /// <remarks>
    /// <para>Result format:</para>
    /// <list type="bullet">
    /// <item><description><strong>results:</strong> List of object arrays, each array represents one row</description></item>
    /// <item><description><strong>columnNames:</strong> Array of column names in the same order as result columns</description></item>
    /// <item><description><strong>DBNull.Value:</strong> Used for NULL database values</description></item>
    /// </list>
    /// <para>This is a low-level method that provides maximum flexibility for result processing.
    /// For higher-level operations, consider using ExecuteScalarAsync or ExecuteNonQueryAsync.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var (results, columns) = await PgSqlAadHelper.ExecuteReaderAsync(connection, 
    ///     "SELECT id, name, email FROM users WHERE active = true");
    /// 
    /// Console.WriteLine($"Columns: {string.Join(", ", columns)}");
    /// 
    /// foreach (var row in results)
    /// {
    ///     int id = Convert.ToInt32(row[0]);
    ///     string name = row[1]?.ToString() ?? "N/A";
    ///     string email = row[2]?.ToString() ?? "N/A";
    ///     Console.WriteLine($"User: {id}, {name}, {email}");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when conn or sql is null.</exception>
    /// <exception cref="ArgumentException">Thrown when sql is empty or whitespace.</exception>
    /// <exception cref="InvalidOperationException">Thrown when connection is not open and cannot be opened.</exception>
    /// <exception cref="NpgsqlException">Thrown when SQL execution fails.</exception>
    public static async Task<(List<object[]> results, string[] columnNames)> ExecuteReaderAsync(NpgsqlConnection conn, string sql)
    {
        if (conn == null) throw new ArgumentNullException(nameof(conn));
        if (string.IsNullOrWhiteSpace(sql)) throw new ArgumentException("SQL command cannot be empty", nameof(sql));

        await using var cmd = new NpgsqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        
        var results = new List<object[]>();
        var columnNames = new string[reader.FieldCount];
        
        // Get column names
        for (int i = 0; i < reader.FieldCount; i++)
        {
            columnNames[i] = reader.GetName(i);
        }
        
        while (await reader.ReadAsync())
        {
            var row = new object[reader.FieldCount];
            for (int i = 0; i < reader.FieldCount; i++)
            {
                row[i] = reader.IsDBNull(i) ? DBNull.Value : reader.GetValue(i);
            }
            results.Add(row);
        }
        
        return (results, columnNames);
    }

    /// <summary>
    /// Retrieves a list of all available databases on the PostgreSQL server.
    /// Excludes system template databases and returns results ordered alphabetically.
    /// </summary>
    /// <param name="dataSource">Configured Npgsql data source with authentication.</param>
    /// <returns>Tuple containing database names and column information.</returns>
    /// <remarks>
    /// <para>Query details:</para>
    /// <list type="bullet">
    /// <item><description>Connects to the PostgreSQL instance</description></item>
    /// <item><description>Queries pg_database system catalog</description></item>
    /// <item><description>Excludes template databases (datistemplate = false)</description></item>
    /// <item><description>Orders results by database name</description></item>
    /// </list>
    /// <para>Useful for database discovery and connection validation.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var (databases, columns) = await PgSqlAadHelper.ListDatabasesAsync(dataSource);
    /// Console.WriteLine("Available databases:");
    /// foreach (var db in databases)
    /// {
    ///     Console.WriteLine($"  - {db[0]}");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when dataSource is null.</exception>
    /// <exception cref="NpgsqlException">Thrown when database query fails.</exception>
    public static async Task<(List<object[]> results, string[] columnNames)> ListDatabasesAsync(NpgsqlDataSource dataSource)
    {
        if (dataSource == null) throw new ArgumentNullException(nameof(dataSource));

        await using var conn = await dataSource.OpenConnectionAsync();
        
        return await ExecuteReaderAsync(conn, 
            "SELECT datname FROM pg_database WHERE datistemplate = false ORDER BY datname");
    }

    /// <summary>
    /// Executes a single SQL command and returns the results
    /// </summary>
    /// <param name="dataSource">Npgsql data source</param>
    /// <param name="command">SQL command to execute</param>
    /// <returns>Tuple containing results and column names</returns>
    public static async Task<(List<object[]> results, string[] columnNames)> ExecuteCommandAsync(NpgsqlDataSource dataSource, string command)
    {
        if (dataSource == null) throw new ArgumentNullException(nameof(dataSource));
        if (string.IsNullOrWhiteSpace(command)) throw new ArgumentException("SQL command cannot be empty", nameof(command));

        await using var conn = await dataSource.OpenConnectionAsync();
        
        return await ExecuteReaderAsync(conn, command);
    }

    /// <summary>
    /// Executes SQL commands from a string (multiple commands separated by semicolons)
    /// </summary>
    /// <param name="dataSource">Npgsql data source</param>
    /// <param name="commands">SQL commands to execute</param>
    /// <returns>Number of commands executed successfully</returns>
    public static async Task<int> ExecuteFileAsync(NpgsqlDataSource dataSource, string commands)
    {
        if (dataSource == null) throw new ArgumentNullException(nameof(dataSource));
        if (string.IsNullOrWhiteSpace(commands)) throw new ArgumentException("SQL commands cannot be empty", nameof(commands));

        await using var conn = await dataSource.OpenConnectionAsync();
        
        int executedCount = 0;
        // Split commands by semicolon and execute each
        var commandList = commands.Split(';', StringSplitOptions.RemoveEmptyEntries);
        foreach (var cmd in commandList)
        {
            if (!string.IsNullOrWhiteSpace(cmd))
            {
                await ExecuteNonQueryAsync(conn, cmd.Trim());
                executedCount++;
            }
        }
        return executedCount;
    }
    #endregion
}