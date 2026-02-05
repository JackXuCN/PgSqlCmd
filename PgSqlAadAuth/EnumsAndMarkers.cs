﻿namespace PgSqlAadAuth;

/// <summary>
/// Non-static logger marker class that resolves CS0718 compiler error.
/// This class serves as a type-safe marker for dependency injection and logging scenarios
/// where a non-static type parameter is required by the DI container or logging framework.
/// </summary>
/// <remarks>
/// This marker class is used to work around the limitation that static classes cannot be used
/// as generic type parameters in dependency injection scenarios. It provides a lightweight,
/// instantiable type that can be used for type-safe service registration and resolution.
/// </remarks>
/// <example>
/// <code>
/// // Used in dependency injection scenarios where a non-static type is required
/// services.AddSingleton&lt;PgSqlAadLoggerMarker&gt;();
/// services.AddLogging(builder =&gt; builder.AddProvider&lt;PgSqlAadLoggerMarker&gt;());
/// </code>
/// </example>
internal class PgSqlAadLoggerMarker { }

/// <summary>
/// Enumeration of supported Azure Active Directory authentication methods for PostgreSQL connections.
/// Defines the available authentication strategies for connecting to PostgreSQL databases with Azure AD integration.
/// </summary>
/// <remarks>
/// <para>This enumeration supports five distinct authentication methods:</para>
/// <list type="bullet">
/// <item><description><strong>Local:</strong> Traditional PostgreSQL username/password authentication</description></item>
/// <item><description><strong>ManagedIdentity:</strong> Azure system-assigned or user-assigned managed identities</description></item>
/// <item><description><strong>ServicePrincipal:</strong> Azure AD application credentials (client ID and secret)</description></item>
/// <item><description><strong>AadUserPassword:</strong> Azure AD username/password (without MFA support)</description></item>
/// <item><description><strong>AadInteractive:</strong> Interactive browser-based authentication with MFA support</description></item>
/// </list>
/// <para>Each authentication method has specific requirements and use cases. The choice depends on your deployment scenario, security requirements, and automation needs.</para>
/// </remarks>
/// <example>
/// <code>
/// // Local authentication for development
/// var options = new PgSqlConnectionOptions
/// {
///     AuthType = AuthenticationType.Local,
///     LocalUsername = "postgres",
///     LocalPassword = "password"
/// };
/// 
/// // Managed Identity for Azure deployments
/// var options = new PgSqlConnectionOptions
/// {
///     AuthType = AuthenticationType.ManagedIdentity,
///     MsiClientId = "your-client-id" // Optional for user-assigned
/// };
/// 
/// // Service Principal for automated processes
/// var options = new PgSqlConnectionOptions
/// {
///     AuthType = AuthenticationType.ServicePrincipal,
///     SpTenantId = "tenant-id",
///     SpClientId = "client-id",
///     SpClientSecret = "client-secret"
/// };
/// </code>
/// </example>
public enum AuthenticationType
{
    /// <summary>
    /// Local PostgreSQL username/password authentication.
    /// Uses traditional PostgreSQL authentication with database-specific credentials.
    /// </summary>
    /// <remarks>
    /// This method uses standard PostgreSQL authentication mechanisms without Azure AD integration.
    /// Requires LocalUsername and LocalPassword properties to be configured.
    /// Suitable for local development, on-premises deployments, or when Azure AD is not available.
    /// </remarks>
    Local,

    /// <summary>
    /// Azure Managed Identity authentication (system-assigned or user-assigned).
    /// Uses Azure-managed identities for authentication without explicit credentials.
    /// </summary>
    /// <remarks>
    /// <para>Supports two types of managed identities:</para>
    /// <list type="bullet">
    /// <item><description><strong>System-assigned:</strong> Automatically created and managed by Azure (leave MsiClientId empty)</description></item>
    /// <item><description><strong>User-assigned:</strong> Manually created and managed identity (provide MsiClientId)</description></item>
    /// </list>
    /// <para>Ideal for Azure deployments where credential management should be automated.</para>
    /// </remarks>
    ManagedIdentity,

    /// <summary>
    /// Azure Service Principal authentication using application credentials.
    /// Uses Azure AD application (client ID and secret) for automated authentication.
    /// </summary>
    /// <remarks>
    /// <para>Requires the following configuration:</para>
    /// <list type="bullet">
    /// <item><description>Service Principal registered in Azure AD</description></item>
    /// <item><description>SpTenantId: Azure AD tenant containing the service principal</description></item>
    /// <item><description>SpClientId: Application (client) ID of the service principal</description></item>
    /// <item><description>SpClientSecret: Client secret for the service principal</description></item>
    /// </list>
    /// <para>Best suited for automated processes, CI/CD pipelines, and service-to-service authentication.</para>
    /// </remarks>
    ServicePrincipal,

    /// <summary>
    /// Azure AD User/Password authentication (username and password without MFA).
    /// Uses Azure AD user credentials for authentication without multi-factor authentication.
    /// </summary>
    /// <remarks>
    /// <para>Requirements and limitations:</para>
    /// <list type="bullet">
    /// <item><description>AadTenantId: Azure AD tenant containing the user account</description></item>
    /// <item><description>AadUsername: User Principal Name (UPN) of the Azure AD user</description></item>
    /// <item><description>AadPassword: Password for the Azure AD user account</description></item>
    /// </list>
    /// <para><strong>Important:</strong> This method does NOT support multi-factor authentication (MFA).
    /// For MFA scenarios, use AadInteractive authentication type instead.</para>
    /// <para>Suitable for development environments and automated testing scenarios.</para>
    /// </remarks>
    AadUserPassword,

    /// <summary>
    /// Azure AD Interactive Browser authentication with multi-factor authentication support.
    /// Uses interactive browser-based authentication with automatic Azure CLI fallback.
    /// </summary>
    /// <remarks>
    /// <para>Advanced authentication features:</para>
    /// <list type="bullet">
    /// <item><description>Automatic Azure CLI authentication check and verification</description></item>
    /// <item><description>Interactive browser login with MFA support</description></item>
    /// <item><description>User identity verification against expected username</description></item>
    /// <item><description>Automatic token refresh with configurable intervals</description></item>
    /// </list>
    /// <para>Ideal for interactive applications, development environments, and scenarios requiring MFA.
    /// Provides the best user experience by leveraging existing Azure CLI sessions when available.</para>
    /// </remarks>
    AadInteractive
}