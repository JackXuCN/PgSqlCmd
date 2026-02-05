﻿using Npgsql;
using System.ComponentModel;

namespace PgSqlAadAuth;

/// <summary>
/// PostgreSQL + Azure AD connection configuration model.
/// Provides a comprehensive configuration model for PostgreSQL connections with Azure Active Directory authentication support.
/// Supports multiple authentication methods including local, managed identity, service principal, and interactive authentication.
/// </summary>
/// <remarks>
/// This class serves as the central configuration model for all PostgreSQL connection scenarios.
/// It provides validation logic specific to each authentication type and builds appropriate connection strings.
/// The configuration supports both traditional PostgreSQL authentication and modern Azure AD integration.
/// </remarks>
/// <example>
/// <code>
/// // Local authentication
/// var localOptions = new PgSqlConnectionOptions
/// {
///     Host = "localhost",
///     Database = "mydb",
///     AuthType = AuthenticationType.Local,
///     LocalUsername = "postgres",
///     LocalPassword = "password"
/// };
/// 
/// // Azure AD with Managed Identity
/// var msiOptions = new PgSqlConnectionOptions
/// {
///     Host = "server.postgres.database.azure.com",
///     Database = "mydb", 
///     AuthType = AuthenticationType.ManagedIdentity,
///     MsiClientId = "your-client-id" // Optional for user-assigned MSI
/// };
/// </code>
/// </example>
public class PgSqlConnectionOptions
{
    /// <summary>
    /// PostgreSQL host address or server name.
    /// For Azure PostgreSQL, use format: servername.postgres.database.azure.com
    /// For local PostgreSQL, use: localhost or 127.0.0.1
    /// </summary>
    /// <example>myserver.postgres.database.azure.com</example>
    /// <remarks>This is a required property and cannot be null or empty.</remarks>
    public required string Host { get; set; }

    /// <summary>
    /// PostgreSQL server port number. Default is 5432.
    /// </summary>
    /// <value>5432</value>
    /// <remarks>Can be overridden for non-standard PostgreSQL installations.</remarks>
    public int Port { get; set; } = 5432;

    /// <summary>
    /// Target database name for connection.
    /// </summary>
    /// <example>postgres, myappdb, analytics</example>
    /// <remarks>This is a required property and must specify an existing database.</remarks>
    public required string Database { get; set; }

    /// <summary>
    /// Authentication method to use for PostgreSQL connection.
    /// Determines which credentials and authentication flow will be used.
    /// </summary>
    /// <remarks>
    /// Available options:
    /// - Local: Traditional PostgreSQL username/password
    /// - ManagedIdentity: Azure Managed Identity (system or user-assigned)
    /// - ServicePrincipal: Azure AD Service Principal
    /// - AadUserPassword: Azure AD username/password (no MFA)
    /// - AadInteractive: Azure AD interactive browser (with MFA support)
    /// </remarks>
    public required AuthenticationType AuthType { get; set; }

    #region Local Authentication (Required for AuthType=Local)
    /// <summary>
    /// Local PostgreSQL authentication username.
    /// Required when AuthType is set to Local.
    /// </summary>
    /// <example>postgres, myapp_user, admin</example>
    /// <remarks>
    /// This property is required for local authentication and should contain
    /// a valid PostgreSQL username that exists in the pg_user system catalog.
    /// </remarks>
    public string? LocalUsername { get; set; }

    /// <summary>
    /// Local PostgreSQL authentication password.
    /// Required when AuthType is set to Local.
    /// </summary>
    /// <remarks>
    /// This property is required for local authentication and should contain
    /// the password corresponding to the LocalUsername.
    /// Consider using secure credential storage for production environments.
    /// </remarks>
    public string? LocalPassword { get; set; }
    #endregion

    #region MSI Configuration (Required for User-Assigned MSI; Optional for System-Assigned)
    /// <summary>
    /// User-Assigned Managed Identity Client ID.
    /// Required for user-assigned managed identity authentication.
    /// Leave empty or null for system-assigned managed identity.
    /// </summary>
    /// <example>12345678-1234-1234-1234-123456789abc</example>
    /// <remarks>
    /// When using system-assigned managed identity, this property should be left null or empty.
    /// For user-assigned managed identity, provide the Client ID of the managed identity resource.
    /// </remarks>
    public string? MsiClientId { get; set; }
    #endregion

    #region SP Configuration (Required for AuthType=ServicePrincipal)
    /// <summary>
    /// Azure AD Service Principal Tenant ID.
    /// Required when AuthType is set to ServicePrincipal.
    /// </summary>
    /// <example>12345678-1234-1234-1234-123456789abc</example>
    /// <remarks>
    /// This is the Azure AD tenant where the service principal is registered.
    /// Can be found in Azure Portal > Azure Active Directory > Properties > Tenant ID.
    /// </remarks>
    public string? SpTenantId { get; set; }

    /// <summary>
    /// Azure AD Service Principal Client ID (Application ID).
    /// Used as the username for AAD authentication.
    /// </summary>
    /// <example>12345678-1234-1234-1234-123456789abc</example>
    /// <remarks>
    /// This is the Application (Client) ID of the service principal/app registration.
    /// Can be found in Azure Portal > App registrations > Your app > Application (client) ID.
    /// </remarks>
    public string? SpClientId { get; set; }

    /// <summary>
    /// Azure AD Service Principal Client Secret.
    /// Required for service principal authentication.
    /// </summary>
    /// <remarks>
    /// This is the client secret created for the service principal.
    /// Consider using secure credential storage and rotation policies for production environments.
    /// </remarks>
    public string? SpClientSecret { get; set; }
    #endregion

    #region AAD User Configuration (Required for AuthType=AadUserPassword)
    /// <summary>
    /// Azure AD Tenant ID for user authentication.
    /// Required when AuthType is set to AadUserPassword or AadInteractive.
    /// </summary>
    /// <example>12345678-1234-1234-1234-123456789abc</example>
    /// <remarks>
    /// This is the Azure AD tenant containing the user account.
    /// Can be found in Azure Portal > Azure Active Directory > Properties > Tenant ID.
    /// </remarks>
    public string? AadTenantId { get; set; }

    /// <summary>
    /// Azure AD User Principal Name (UPN).
    /// Used as username for AAD authentication (e.g., user@tenant.onmicrosoft.com).
    /// </summary>
    /// <example>user@domain.onmicrosoft.com, john.smith@company.com</example>
    /// <remarks>
    /// This should be the full UPN of the Azure AD user.
    /// For AADInteractive auth type, this is used to verify the authenticated user matches expectations.
    /// </remarks>
    public string? AadUsername { get; set; }

    /// <summary>
    /// Azure AD User Password.
    /// Required for AAD user/password authentication (non-MFA only).
    /// </summary>
    /// <remarks>
    /// This authentication method does NOT support multi-factor authentication (MFA).
    /// For MFA scenarios, use AadInteractive authentication type instead.
    /// Consider using secure credential storage for production environments.
    /// </remarks>
    public string? AadPassword { get; set; }
    #endregion

    #region Token Refresh Configuration (Common for AAD Auth)
    /// <summary>
    /// Azure AD token refresh interval for periodic password provider.
    /// Default: 4 hours. Must be less than Azure AD token lifetime (1 hour).
    /// </summary>
    /// <value>TimeSpan.FromHours(4)</value>
    /// <remarks>
    /// This determines how often the AAD token is refreshed in the connection pool.
    /// Azure AD tokens have a 1-hour lifetime, so refresh should occur before expiration.
    /// Recommended value: 30-50 minutes to ensure tokens remain valid.
    /// </remarks>
    public TimeSpan TokenRefreshInterval { get; set; } = TimeSpan.FromHours(4);

    /// <summary>
    /// Azure AD token refresh timeout for periodic password provider.
    /// Default: 10 seconds.
    /// </summary>
    /// <value>TimeSpan.FromSeconds(10)</value>
    /// <remarks>
    /// Maximum time to wait for token refresh operations.
    /// Increase for slower network conditions or complex authentication scenarios.
    /// </remarks>
    public TimeSpan TokenRefreshTimeout { get; set; } = TimeSpan.FromSeconds(10);
    #endregion

    #region Connection Configuration
    /// <summary>
    /// Database connection timeout in seconds.
    /// Default: 15 seconds.
    /// </summary>
    /// <value>15</value>
    /// <remarks>
    /// Maximum time to wait while establishing a connection to PostgreSQL.
    /// Increase for slow network conditions or distant servers.
    /// For AAD Interactive authentication, consider longer timeouts (30-120 seconds)
    /// to accommodate MFA processes.
    /// </remarks>
    public int ConnectionTimeout { get; set; } = 15;

    /// <summary>
    /// Database command execution timeout in seconds.
    /// Default: 30 seconds.
    /// </summary>
    /// <value>30</value>
    /// <remarks>
    /// Maximum time to wait for command execution to complete.
    /// Increase for long-running queries or complex operations.
    /// Set to 0 for infinite timeout (use with caution).
    /// </remarks>
    public int CommandTimeout { get; set; } = 30;
    #endregion

    /// <summary>
    /// Validates the configuration based on the selected authentication type.
    /// Ensures all required properties are set for the specific authentication method.
    /// </summary>
    /// <exception cref="ArgumentNullException">
    /// Thrown when required properties are null or empty for the selected AuthType.
    /// </exception>
    /// <exception cref="InvalidEnumArgumentException">
    /// Thrown when AuthType contains an invalid or undefined value.
    /// </exception>
    /// <remarks>
    /// <para>Validation rules by authentication type:</para>
    /// <list type="bullet">
    /// <item><description><strong>Local:</strong> Requires LocalUsername and LocalPassword</description></item>
    /// <item><description><strong>ManagedIdentity:</strong> MsiClientId optional (empty = system-assigned)</description></item>
    /// <item><description><strong>ServicePrincipal:</strong> Requires SpTenantId, SpClientId, SpClientSecret</description></item>
    /// <item><description><strong>AadUserPassword:</strong> Requires AadTenantId, AadUsername, AadPassword</description></item>
    /// <item><description><strong>AadInteractive:</strong> Requires AadTenantId, AadUsername</description></item>
    /// </list>
    /// </remarks>
    /// <example>
    /// <code>
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "localhost",
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.Local,
    ///     LocalUsername = "postgres",
    ///     LocalPassword = "password"
    /// };
    /// options.Validate(); // Validates configuration
    /// </code>
    /// </example>
    public void Validate()
    {
        // Basic validation
        if (string.IsNullOrWhiteSpace(Host))
            throw new ArgumentNullException(nameof(Host), "PostgreSQL host address cannot be empty");
        if (string.IsNullOrWhiteSpace(Database))
            throw new ArgumentNullException(nameof(Database), "Database name cannot be empty");
        if (!Enum.IsDefined(typeof(AuthenticationType), AuthType))
            throw new InvalidEnumArgumentException(nameof(AuthType), (int)AuthType, typeof(AuthenticationType));

        // Validation by authentication type
        switch (AuthType)
        {
            case AuthenticationType.Local:
                if (string.IsNullOrWhiteSpace(LocalUsername))
                    throw new ArgumentNullException(nameof(LocalUsername), "Local authentication username cannot be empty");
                if (string.IsNullOrWhiteSpace(LocalPassword))
                    throw new ArgumentNullException(nameof(LocalPassword), "Local authentication password cannot be empty");
                break;

            case AuthenticationType.ManagedIdentity:
                // No validation for System-Assigned MSI (MsiClientId empty)
                // If MsiClientId is provided (User-Assigned), ensure it's not empty
                if (!string.IsNullOrWhiteSpace(MsiClientId) && string.IsNullOrWhiteSpace(MsiClientId.Trim()))
                    throw new ArgumentNullException(nameof(MsiClientId), "User-Assigned MSI Client ID cannot be empty");
                break;

            case AuthenticationType.ServicePrincipal:
                if (string.IsNullOrWhiteSpace(SpTenantId))
                    throw new ArgumentNullException(nameof(SpTenantId), "SP Tenant ID cannot be empty");
                if (string.IsNullOrWhiteSpace(SpClientId))
                    throw new ArgumentNullException(nameof(SpClientId), "SP Client ID (username for AAD auth) cannot be empty");
                if (string.IsNullOrWhiteSpace(SpClientSecret))
                    throw new ArgumentNullException(nameof(SpClientSecret), "SP Client Secret cannot be empty");
                break;

            case AuthenticationType.AadUserPassword:
                if (string.IsNullOrWhiteSpace(AadTenantId))
                    throw new ArgumentNullException(nameof(AadTenantId), "AAD Tenant ID cannot be empty");
                if (string.IsNullOrWhiteSpace(AadUsername))
                    throw new ArgumentNullException(nameof(AadUsername), "AAD User UPN (username for AAD auth) cannot be empty");
                if (string.IsNullOrWhiteSpace(AadPassword))
                    throw new ArgumentNullException(nameof(AadPassword), "AAD user password cannot be empty");
                break;

            case AuthenticationType.AadInteractive:
                if (string.IsNullOrWhiteSpace(AadTenantId))
                    throw new ArgumentNullException(nameof(AadTenantId), "AAD Tenant ID cannot be empty");
                if (string.IsNullOrWhiteSpace(AadUsername))
                    throw new ArgumentNullException(nameof(AadUsername), "AAD User UPN (username for AAD auth) cannot be empty");
                break;
        }
    }

    /// <summary>
    /// Builds a PostgreSQL connection string based on the configured authentication type.
    /// Handles different authentication methods by setting appropriate username/password values.
    /// </summary>
    /// <returns>A complete Npgsql connection string configured for the selected authentication type.</returns>
    /// <remarks>
    /// <para>Connection string construction by authentication type:</para>
    /// <list type="bullet">
    /// <item><description><strong>Local:</strong> Uses LocalUsername and LocalPassword directly</description></item>
    /// <item><description><strong>ManagedIdentity:</strong> Uses MsiClientId as username (or empty for system-assigned)</description></item>
    /// <item><description><strong>ServicePrincipal:</strong> Uses SpClientId as username, password replaced with token</description></item>
    /// <item><description><strong>AadUserPassword:</strong> Uses AadUsername as username, password replaced with token</description></item>
    /// <item><description><strong>AadInteractive:</strong> Uses AadUsername as username, password replaced with token</description></item>
    /// </list>
    /// <para>For AAD authentication types, the password field is left empty and will be replaced with AAD tokens by the periodic password provider.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "localhost",
    ///     Port = 5432,
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.Local,
    ///     LocalUsername = "postgres",
    ///     LocalPassword = "password"
    /// };
    /// string connStr = options.BuildBaseConnectionString();
    /// // Results in: "Host=localhost;Port=5432;Database=mydb;Username=postgres;Password=password;Pooling=True;Timeout=15;Command Timeout=30;Ssl Mode=Require"
    /// </code>
    /// </example>
    public string BuildBaseConnectionString()
    {
        var csb = new NpgsqlConnectionStringBuilder
        {
            Host = Host,
            Port = Port,
            Database = Database,
            Pooling = true,
            Timeout = ConnectionTimeout,          // Connection timeout (configurable)
            CommandTimeout = CommandTimeout,    // Command timeout (configurable)
            SslMode = Npgsql.SslMode.Require // Azure PostgreSQL enforces SSL
        };

        // Set username/password based on authentication type
        switch (AuthType)
        {
            // Local authentication: use local credentials
            case AuthenticationType.Local:
                csb.Username = LocalUsername;
                csb.Password = LocalPassword;
                break;

            // Managed Identity: use MSI Client ID (User-Assigned) or empty (System-Assigned)
            case AuthenticationType.ManagedIdentity:
                csb.Username = MsiClientId ?? string.Empty; // Empty = System-Assigned MSI
                csb.Password = string.Empty; // Password is replaced with AAD token
                break;

            // Service Principal: use SP Client ID as username
            case AuthenticationType.ServicePrincipal:
                csb.Username = SpClientId;
                csb.Password = string.Empty; // Password is replaced with AAD token
                break;

            // AAD User/Password: use AAD User UPN as username
            case AuthenticationType.AadUserPassword:
                csb.Username = AadUsername;
                csb.Password = string.Empty; // Password is replaced with AAD token
                break;

            // AAD Interactive: use AAD User UPN as username
            case AuthenticationType.AadInteractive:
                csb.Username = AadUsername;
                csb.Password = string.Empty; // Password is replaced with AAD token
                break;
        }

        return csb.ToString();
    }
}