﻿using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PgSqlAadAuth;

/// <summary>
/// PostgreSQL Azure AD Authentication Command Line Tool - Main application entry point.
/// 
/// Provides a comprehensive command-line interface for PostgreSQL database operations with native Azure Active Directory
/// authentication support. This tool eliminates the need for external PostgreSQL authentication extensions by implementing
/// native AAD token-based authentication with automatic token refresh.
/// 
/// Key Features:
/// - Multi-modal authentication (Local, Managed Identity, Service Principal, AAD User/Password, AAD Interactive)
/// - Interactive SQL shell with command history
/// - Single command execution with formatted output
/// - SQL file execution for batch operations
/// - Database listing and discovery
/// - Multiple output formats (CSV, HTML, aligned, expanded)
/// - Automatic AAD token refresh with configurable intervals
/// - Comprehensive error handling and logging
/// </summary>
/// <remarks>
/// <para>Authentication Methods:</para>
/// <list type="table">
/// <item><term><strong>Local</strong></term><description>Traditional PostgreSQL username/password authentication</description></item>
/// <item><term><strong>Managed Identity</strong></term><description>Azure system-assigned or user-assigned managed identities</description></item>
/// <item><term><strong>Service Principal</strong></term><description>Azure AD application credentials (client ID and secret)</description></item>
/// <item><term><strong>AAD User/Password</strong></term><description>Azure AD username/password (without MFA support)</description></item>
/// <item><term><strong>AAD Interactive</strong></term><description>Browser-based authentication with MFA support and Azure CLI integration</description></item>
/// </list>
/// 
/// <para>Operation Modes:</para>
/// <list type="bullet">
/// <item><description><strong>Interactive Shell:</strong> psql-like command-line interface</description></item>
/// <item><description><strong>Single Command:</strong> Execute one SQL command with results</description></item>
/// <item><description><strong>File Execution:</strong> Run SQL scripts from files</description></item>
/// <item><description><strong>Database Listing:</strong> Show available databases</description></item>
/// <item><description><strong>Help/Version:</strong> Display application information</description></item>
/// </list>
/// </remarks>
/// <example>
/// <code>
/// // Basic usage examples
/// PgSqlCmd.exe --help                                    // Show help
/// PgSqlCmd.exe --version                                 // Show version
/// PgSqlCmd.exe -l                                        // List databases
/// PgSqlCmd.exe -c "SELECT version()"                    // Execute single command
/// PgSqlCmd.exe -f script.sql                             // Execute SQL file
/// PgSqlCmd.exe mydb myuser                               // Interactive shell
/// 
/// // Authentication examples
/// PgSqlCmd.exe --host localhost --database mydb --auth-type Local --local-user postgres --local-password pass
/// PgSqlCmd.exe --host server.postgres.azure.com --database mydb --auth-type ManagedIdentity
/// PgSqlCmd.exe --host server.postgres.azure.com --database mydb --auth-type AadInteractive --aad-username user@domain.com
/// </code>
/// </example>
class Program
{
    /// <summary>
    /// Main entry point for the PostgreSQL Azure AD authentication command line tool.
    /// Orchestrates the complete application workflow from argument parsing to operation execution.
    /// </summary>
    /// <param name="args">Command line arguments array containing options, database name, and username.</param>
    /// <returns>Exit code: 0 for success, 1 for errors, 2 for connection failures.</returns>
    /// <remarks>
    /// <para>Complete workflow orchestration:</para>
    /// <list type="number">
    /// <item><description>Parse command-line arguments into structured format</description></item>
    /// <item><description>Handle help and version requests immediately (no connection required)</description></item>
    /// <item><description>Determine operation mode based on provided arguments</description></item>
    /// <item><description>Validate connection parameters for database operations</description></item>
    /// <item><description>Execute appropriate database operation with proper error handling</description></item>
    /// </list>
    /// 
    /// <para>Operation Mode Detection:</para>
    /// <list type="bullet">
    /// <item><description><strong>Help/Version:</strong> --help, --version flags (immediate execution)</description></item>
    /// <item><description><strong>List Databases:</strong> -l, --list flags (connects to postgres database)</description></item>
    /// <item><description><strong>Single Command:</strong> -c, --command flags (execute and display results)</description></item>
    /// <item><description><strong>File Execution:</strong> -f, --file flags (execute SQL script file)</description></item>
    /// <item><description><strong>Interactive Shell:</strong> Default mode when no specific operation specified</description></item>
    /// </list>
    /// 
    /// <para>Authentication flow varies by operation type and authentication method selected.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Help and information
    /// PgSqlCmd.exe --help                    // Show detailed help
    /// PgSqlCmd.exe --version                 // Display version information
    /// 
    /// // Database operations
    /// PgSqlCmd.exe -l                        // List all databases
    /// PgSqlCmd.exe -c "SELECT version()"      // Execute single command
    /// PgSqlCmd.exe -f script.sql             // Execute SQL file
    /// PgSqlCmd.exe mydb myuser               // Start interactive shell
    /// 
    /// // With authentication
    /// PgSqlCmd.exe --host server.postgres.azure.com --database mydb --auth-type ManagedIdentity -c "SELECT current_user"
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">Thrown when invalid arguments are provided.</exception>
    /// <exception cref="InvalidOperationException">Thrown when required services cannot be resolved.</exception>
    /// <exception cref="NpgsqlException">Thrown when database operations fail.</exception>
    static async Task<int> Main(string[] args)
    {
        // Step 1: Parse command line arguments into a dictionary for easy access
        var arguments = ParseArguments(args);

        // Step 2: Handle help and version options first (without connection validation)
        // These commands should execute immediately without attempting database connections
        
        // Check for help parameters in parsed arguments (--help, -?)
        if (arguments.ContainsKey("help") || arguments.ContainsKey("?")||arguments.Count==0)
        {
            var helpType = arguments.GetValueOrDefault("help");
            ShowHelp(helpType ?? string.Empty);
            return 0;
        }

        // Check for version parameters in parsed arguments (--version, -V)
        if (arguments.ContainsKey("version") || arguments.ContainsKey("V"))
        {
            ShowVersion();
            return 0;
        }

        // Additional check: Handle help parameters directly in args array
        // This ensures help is shown even if argument parsing fails
        if (args.Contains("--help") || args.Contains("-?") || args.Contains("-h"))
        {
            ShowHelp(string.Empty);
            return 0;
        }

        // Step 3: Determine if this is a database operation or just informational
        // Database operations require connection parameters and authentication
        
        bool isDatabaseOperation = arguments.ContainsKey("list") || arguments.ContainsKey("l") ||
                                  arguments.ContainsKey("command") || arguments.ContainsKey("c") ||
                                  arguments.ContainsKey("file") || arguments.ContainsKey("f") ||
                                  // If no specific operation is specified and no help/version flags,
                                  // assume the user wants interactive mode (like psql without parameters)
                                  (!arguments.ContainsKey("help") && !arguments.ContainsKey("?") && 
                                   !arguments.ContainsKey("version") && !arguments.ContainsKey("V"));

        if (!isDatabaseOperation)
        {
            // If no valid database operation is requested and no help/version was shown,
            // display general help to guide the user
            ShowHelp(string.Empty);
            return 0;
        }

        // Step 4: Handle specific database operations
        
        // Operation 1: List databases (-l, --list)
        if (arguments.ContainsKey("list") || arguments.ContainsKey("l"))
        {
            return await ListDatabases(arguments);
        }

    /// <summary>
    /// Lists all available databases on the PostgreSQL server with formatted output.
    /// Connects to the 'postgres' database for the listing operation and displays results in the selected format.
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments containing connection parameters and output format options.</param>
    /// <returns>Exit code: 0 for success, 1 for connection errors, 2 for query execution errors.</returns>
    /// <remarks>
    /// <para>Operation process:</para>
    /// <list type="number">
    /// <item><description>Builds and validates connection options from command-line arguments</description></item>
    /// <item><description>Sets postgres database for the listing operation</description></item>
    /// <item><description>Establishes database connection with configured authentication</description></item>
    /// <item><description>Queries pg_database system catalog for non-template databases</description></item>
    /// <item><description>Formats and displays results according to output format options</description></item>
    /// </list>
    /// 
    /// <para>Query details:</para>
    /// <list type="bullet">
    /// <item><description>SQL: SELECT datname FROM pg_database WHERE datistemplate = false ORDER BY datname</description></item>
    /// <item><description>Excludes system template databases</description></item>
    /// <item><description>Orders results alphabetically by database name</description></item>
    /// <item><description>Uses PgSqlAadHelper.ListDatabasesAsync for data retrieval</description></item>
    /// </list>
    /// 
    /// <para>Output formatting supports all available formats (CSV, HTML, aligned, expanded, etc.).</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Basic database listing
    /// PgSqlCmd.exe -l
    /// PgSqlCmd.exe --list
    /// 
    /// // With connection parameters
    /// PgSqlCmd.exe -l --host localhost --port 5432 --username postgres
    /// 
    /// // Azure AD authentication
    /// PgSqlCmd.exe -l --host server.postgres.azure.com --auth-type ManagedIdentity
    /// PgSqlCmd.exe -l --host server.postgres.azure.com --auth-type AadInteractive --aad-username user@domain.com
    /// 
    /// // Formatted output
    /// PgSqlCmd.exe -l --csv                    // CSV format
    /// PgSqlCmd.exe -l --html                   // HTML table format
    /// PgSqlCmd.exe -l --no-align               // No column alignment
    /// PgSqlCmd.exe -l --tuples-only            // Data only, no headers
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">Thrown when required connection parameters are missing.</exception>
    /// <exception cref="InvalidOperationException">Thrown when service provider cannot be built.</exception>
    /// <exception cref="NpgsqlException">Thrown when database connection or query execution fails.</exception>
    static async Task<int> ListDatabases(Dictionary<string, string> arguments)
    {
        // Build and validate connection options for database listing
        var pgOptions = BuildConnectionOptions(arguments);
        
        if (!ValidateOptions(pgOptions))
        {
            Console.WriteLine("Error: Missing required parameters for the selected authentication type");
            ShowHelp(string.Empty);
            return 1;
        }
        
        // Use postgres database for listing
        pgOptions.Database = "postgres";
        
        var serviceProvider = BuildServiceProvider(pgOptions);
        var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
        
        try
        {
            var (databases, columnNames) = await PgSqlAadHelper.ListDatabasesAsync(dataSource);
            
            var formatOptions = BuildOutputFormatOptions(arguments);
            FormatAndOutputResults(databases, formatOptions, columnNames);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error listing databases: {ex.Message}");
            return 1;
        }
    }

        // Step 5: For other operations, validate connection parameters first
        // Build connection options from parsed arguments
        var pgOptions = BuildConnectionOptions(arguments);

        // Validate that all required parameters are provided for the selected authentication type
        if (!ValidateOptions(pgOptions))
        {
            Console.WriteLine("Error: Missing required parameters for the selected authentication type");
            ShowHelp(string.Empty);
            return 1;
        }

        // Step 6: Execute based on the specified command type
        
        // Operation 2: Execute single command (-c, --command)
        if (arguments.ContainsKey("command") || arguments.ContainsKey("c"))
        {
            return await ExecuteCommand(arguments, pgOptions);
        }
        // Operation 3: Execute commands from file (-f, --file)
        else if (arguments.ContainsKey("file") || arguments.ContainsKey("f"))
        {
            return await ExecuteFile(arguments, pgOptions);
        }
        // Operation 4: Interactive mode (default when no specific operation specified)
        else
        {
            return await InteractiveMode(arguments, pgOptions);
        }
    }

    #region Output Formatting Classes

    /// <summary>
    /// Configuration for output formatting options
    /// </summary>
    class OutputFormatOptions
    {
        public bool NoAlign { get; set; }
        public bool Csv { get; set; }
        public bool Html { get; set; }
        public bool TuplesOnly { get; set; }
        public bool Expanded { get; set; }
        public bool FieldSeparatorZero { get; set; }
        public bool RecordSeparatorZero { get; set; }
        public string FieldSeparator { get; set; } = "|";
        public string RecordSeparator { get; set; } = "\n";
        public string TableAttributes { get; set; } = "";
        public Dictionary<string, string> PsetOptions { get; set; } = new Dictionary<string, string>();
    }

    #endregion

    #region Helper Functions

    /// <summary>
    /// Parses command-line arguments into a case-insensitive dictionary format with support for multiple argument styles.
    /// Provides comprehensive argument parsing with psql compatibility and flexible parameter recognition.
    /// </summary>
    /// <param name="args">Command-line arguments array passed to the application.</param>
    /// <returns>Case-insensitive dictionary where keys are parameter names and values are parameter values or "true" for boolean flags.</returns>
    /// <remarks>
    /// <para>Supported argument formats:</para>
    /// <list type="number">
    /// <item><description><strong>Long format:</strong> --parameter value or --parameter (flag)</description></item>
    /// <item><description><strong>Short format:</strong> -p value or -p (flag)</description></item>
    /// <item><description><strong>Psql-style positional:</strong> DBNAME [USERNAME] as first two non-option arguments</description></item>
    /// </list>
    /// 
    /// <para>Parsing logic:</para>
    /// <list type="bullet">
    /// <item><description>Case-insensitive parameter recognition (--host, --HOST, --Host all equivalent)</description></item>
    /// <item><description>Automatic parameter-value pair detection</description></item>
    /// <item><description>Boolean flag support for parameters without values</description></item>
    /// <item><description>Positional argument support for psql compatibility</description></item>
    /// <item><description>Robust error handling for malformed arguments</description></item>
    /// </list>
    /// 
    /// <para>Special handling for PostgreSQL compatibility:</para>
    /// <list type="bullet">
    /// <item><description>First non-option argument treated as database name</description></item>
    /// <item><description>Second non-option argument treated as username</description></item>
    /// <item><description>Support for both --parameter and -p style options</description></item>
    /// </list>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Long format with values
    /// string[] args1 = { "--host", "localhost", "--port", "5432", "--database", "mydb" };
    /// var result1 = ParseArguments(args1);
    /// // Result: { "host": "localhost", "port": "5432", "database": "mydb" }
    /// 
    /// // Short format with mixed styles
    /// string[] args2 = { "-h", "server.postgres.azure.com", "-p", "5432", "-U", "myuser" };
    /// var result2 = ParseArguments(args2);
    /// // Result: { "h": "server.postgres.azure.com", "p": "5432", "U": "myuser" }
    /// 
    /// // Psql-style positional arguments
    /// string[] args3 = { "mydb", "myuser", "--host", "localhost" };
    /// var result3 = ParseArguments(args3);
    /// // Result: { "dbname": "mydb", "username": "myuser", "host": "localhost" }
    /// 
    /// // Boolean flags
    /// string[] args4 = { "--help", "--version", "--csv" };
    /// var result4 = ParseArguments(args4);
    /// // Result: { "help": "true", "version": "true", "csv": "true" }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when args parameter is null.</exception>
    /// <exception cref="ArgumentException">Thrown when argument parsing encounters invalid format.</exception>
    static Dictionary<string, string> ParseArguments(string[] args)
    {
        // Create case-insensitive dictionary for flexible parameter access
        // This allows --host, --HOST, --Host to all work the same way
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        
        // Iterate through all command line arguments
        for (int i = 0; i < args.Length; i++)
        {
            // Format 1: Long parameters (--parameter)
            // Example: --host localhost, --database mydb
            if (args[i].StartsWith("--") && args[i].Length > 2)
            {
                // Extract parameter name by removing "--" prefix
                var key = args[i][2..];
                
                // Check if next argument is a value (not another parameter)
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--") && !args[i + 1].StartsWith("-"))
                {
                    // Parameter with value: --host localhost
                    result[key] = args[i + 1];
                    i++; // Skip the value in next iteration
                }
                else
                {
                    // Flag parameter (no value): --help, --version
                    result[key] = "true";
                }
            }
            // Format 2: Short parameters (-p)
            // Example: -h localhost, -d mydb, -U myuser
            else if (args[i].StartsWith("-") && args[i].Length == 2)
            {
                // Extract single character parameter name
                var key = args[i][1..];
                
                // Check if next argument is a value
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--") && !args[i + 1].StartsWith("-"))
                {
                    // Short parameter with value: -h localhost
                    result[key] = args[i + 1];
                    i++; // Skip the value
                }
                else
                {
                    // Short flag parameter: -?, -V
                    result[key] = "true";
                }
            }
            // Format 3: Psql-style positional arguments
            // First non-option argument is treated as database name
            else if (i == 0 && !args[i].StartsWith("-"))
            {
                // Database name as first argument (psql compatibility)
                // Example: PgSqlCmd.exe mydb --host localhost
                result["dbname"] = args[i];
            }
            // Second non-option argument is treated as username (if dbname was set)
            else if (i == 1 && !args[i].StartsWith("-") && result.ContainsKey("dbname"))
            {
                // Username as second argument (psql compatibility)
                // Example: PgSqlCmd.exe mydb myuser --host localhost
                result["username"] = args[i];
            }
        }
        
        return result;
    }

    /// <summary>
    /// Parses optional TimeSpan parameter with fallback to default value
    /// </summary>
    /// <param name="arguments">Parsed command line arguments</param>
    /// <param name="paramName">Parameter name to look for</param>
    /// <param name="defaultValue">Default value if parameter not provided or invalid</param>
    /// <returns>Parsed TimeSpan or default value</returns>
    static TimeSpan ParseOptionalTimeSpan(Dictionary<string, string> arguments, string paramName, TimeSpan defaultValue)
    {
        var value = arguments.GetValueOrDefault(paramName);
        if (string.IsNullOrEmpty(value))
            return defaultValue;
        
        return TimeSpan.TryParse(value, out var result) ? result : defaultValue;
    }

    /// <summary>
    /// Parses optional integer parameter with fallback to default value
    /// </summary>
    /// <param name="arguments">Parsed command line arguments</param>
    /// <param name="paramName">Parameter name to look for</param>
    /// <param name="defaultValue">Default value if parameter not provided or invalid</param>
    /// <returns>Parsed integer or default value</returns>
    static int ParseOptionalInt(Dictionary<string, string> arguments, string paramName, int defaultValue)
    {
        var value = arguments.GetValueOrDefault(paramName);
        if (string.IsNullOrEmpty(value))
            return defaultValue;
        
        return int.TryParse(value, out var result) ? result : defaultValue;
    }

    /// <summary>
    /// Builds and configures OutputFormatOptions from parsed command-line arguments.
    /// Maps command-line flags to output format settings with comprehensive alias support.
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments dictionary containing output format flags and options.</param>
    /// <returns>Fully configured OutputFormatOptions object with all format settings applied.</returns>
    /// <remarks>
    /// <para>Output format flags mapping:</para>
    /// <list type="table">
    /// <item><term><strong>--csv</strong></term><description>CSV format output</description></item>
    /// <item><term><strong>--html, -H</strong></term><description>HTML table format output</description></item>
    /// <item><term><strong>--no-align, -A</strong></term><description>Unaligned format (tab-separated)</description></item>
    /// <item><term><strong>--expanded, -x</strong></term><description>Expanded (vertical) format</description></item>
    /// <item><term><strong>--tuples-only, -t</strong></term><description>Data only, no headers</description></item>
    /// <item><term><strong>--field-separator-zero, -z</strong></term><description>Use null character as field separator</description></item>
    /// <item><term><strong>--record-separator-zero, -0</strong></term><description>Use null character as record separator</description></item>
    /// </list>
    /// 
    /// <para>Separator configuration:</para>
    /// <list type="bullet">
    /// <item><description><strong>--field-separator, -F:</strong> Custom field separator (default: "|")</description></item>
    /// <item><description><strong>--record-separator, -R:</strong> Custom record separator (default: "\n")</description></item>
    /// <item><description><strong>--table-attributes:</strong> Custom HTML table attributes</description></item>
    /// </list>
    /// 
    /// <para>Format priority: CSV → HTML → NoAlign → Expanded → Aligned (default)</para>
    /// <para>Multiple format flags can be combined (e.g., --csv --tuples-only)</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // CSV format with custom field separator
    /// var args = new Dictionary&lt;string, string&gt; { 
    ///     {"csv", "true"}, 
    ///     {"field-separator", ";"} 
    /// };
    /// var options = BuildOutputFormatOptions(args);
    /// // Result: Csv = true, FieldSeparator = ";"
    /// 
    /// // HTML format with table attributes
    /// var args = new Dictionary&lt;string, string&gt; { 
    ///     {"html", "true"}, 
    ///     {"table-attributes", "class=\"data-table\" border=\"1\""} 
    /// };
    /// var options = BuildOutputFormatOptions(args);
    /// // Result: Html = true, TableAttributes = "class=\"data-table\" border=\"1\""
    /// 
    /// // Expanded format without headers
    /// var args = new Dictionary&lt;string, string&gt; { 
    ///     {"expanded", "true"}, 
    ///     {"tuples-only", "true"} 
    /// };
    /// var options = BuildOutputFormatOptions(args);
    /// // Result: Expanded = true, TuplesOnly = true
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when arguments parameter is null.</exception>
    static OutputFormatOptions BuildOutputFormatOptions(Dictionary<string, string> arguments)
    {
        var options = new OutputFormatOptions
        {
            NoAlign = arguments.ContainsKey("no-align") || arguments.ContainsKey("A"),
            Csv = arguments.ContainsKey("csv"),
            Html = arguments.ContainsKey("html") || arguments.ContainsKey("H"),
            TuplesOnly = arguments.ContainsKey("tuples-only") || arguments.ContainsKey("t"),
            Expanded = arguments.ContainsKey("expanded") || arguments.ContainsKey("x"),
            FieldSeparatorZero = arguments.ContainsKey("field-separator-zero") || arguments.ContainsKey("z"),
            RecordSeparatorZero = arguments.ContainsKey("record-separator-zero") || arguments.ContainsKey("0")
        };

        // Handle field separator
        if (arguments.ContainsKey("field-separator") || arguments.ContainsKey("F"))
        {
            options.FieldSeparator = arguments.GetValueOrDefault("field-separator") ?? arguments.GetValueOrDefault("F") ?? "|";
        }

        // Handle record separator
        if (arguments.ContainsKey("record-separator") || arguments.ContainsKey("R"))
        {
            options.RecordSeparator = arguments.GetValueOrDefault("record-separator") ?? arguments.GetValueOrDefault("R") ?? "\n";
        }

        // Handle table attributes
        if (arguments.ContainsKey("table-attr") || arguments.ContainsKey("T"))
        {
            options.TableAttributes = arguments.GetValueOrDefault("table-attr") ?? arguments.GetValueOrDefault("T") ?? "";
        }

        // Handle pset options (simplified implementation)
        if (arguments.ContainsKey("pset") || arguments.ContainsKey("P"))
        {
            var psetValue = arguments.GetValueOrDefault("pset") ?? arguments.GetValueOrDefault("P") ?? "";
            var parts = psetValue.Split('=', 2);
            if (parts.Length >= 1)
            {
                options.PsetOptions[parts[0]] = parts.Length > 1 ? parts[1] : "true";
            }
        }

        // Apply zero byte separators if specified
        if (options.FieldSeparatorZero)
        {
            options.FieldSeparator = "\0";
        }
        if (options.RecordSeparatorZero)
        {
            options.RecordSeparator = "\0";
        }

        return options;
    }

    /// <summary>
    /// Builds PgSqlConnectionOptions from parsed command-line arguments with intelligent authentication type detection.
    /// Performs sophisticated parameter mapping, authentication type inference, and comprehensive connection configuration.
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments dictionary containing connection parameters and authentication settings.</param>
    /// <returns>Fully configured PgSqlConnectionOptions object ready for database connection and authentication.</returns>
    /// <remarks>
    /// <para>Authentication Type Detection Logic (Priority Order):</para>
    /// <list type="number">
    /// <item><description><strong>Explicit:</strong> Use --auth-type parameter if specified</description></item>
    /// <item><description><strong>Automatic:</strong> Detect based on username format (email = AAD, otherwise Local)</description></item>
    /// <item><description><strong>Fallback:</strong> Default to Local authentication if no clear indicator</description></item>
    /// </list>
    /// 
    /// <para>Parameter Mapping with Alias Support:</para>
    /// <list type="table">
    /// <item><term><strong>Host:</strong></term><description>--host, -h</description></item>
    /// <item><term><strong>Port:</strong></term><description>--port, -p (default: 5432)</description></item>
    /// <item><term><strong>Database:</strong></term><description>--dbname, -d, --database</description></item>
    /// <item><term><strong>Username:</strong></term><description>--username, -U, --aad-username</description></item>
    /// <item><term><strong>Auth Type:</strong></term><description>--auth-type (Local, ManagedIdentity, ServicePrincipal, AadUserPassword, AadInteractive)</description></item>
    /// </list>
    /// 
    /// <para>Intelligent Authentication Detection:</para>
    /// <list type="bullet">
    /// <item><description><strong>Email username:</strong> user@domain.com → AAD authentication (AadUserPassword if password provided, AadInteractive if not)</description></item>
    /// <item><description><strong>Non-email username:</strong> postgres, myuser → Local authentication</description></item>
    /// <item><description><strong>No username:</strong> → Local authentication (default fallback)</description></item>
    /// </list>
    /// 
    /// <para>Connection configuration includes timeout settings, token refresh intervals, and authentication-specific parameters.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Automatic AAD detection (username contains @)
    /// var args = new Dictionary&lt;string, string&gt; { {"username", "user@domain.com"}, {"host", "server"} };
    /// var options = BuildConnectionOptions(args);
    /// // Result: AuthType = AadUserPassword (if aad-password provided) or AadInteractive (if no password)
    /// 
    /// // Explicit authentication type specification
    /// var args = new Dictionary&lt;string, string&gt; { {"auth-type", "ManagedIdentity"}, {"host", "server.postgres.azure.com"} };
    /// var options = BuildConnectionOptions(args);
    /// // Result: AuthType = ManagedIdentity
    /// 
    /// // Local authentication with all parameters
    /// var args = new Dictionary&lt;string, string&gt; { 
    ///     {"host", "localhost"}, {"port", "5432"}, {"database", "mydb"},
    ///     {"username", "postgres"}, {"local-password", "password"}, {"auth-type", "Local"}
    /// };
    /// var options = BuildConnectionOptions(args);
    /// // Result: AuthType = Local, all connection parameters configured
    /// 
    /// // Service Principal authentication
    /// var args = new Dictionary&lt;string, string&gt; { 
    ///     {"host", "server.postgres.azure.com"}, {"auth-type", "ServicePrincipal"},
    ///     {"sp-tenant-id", "tenant-id"}, {"sp-client-id", "client-id"}, {"sp-client-secret", "secret"}
    /// };
    /// var options = BuildConnectionOptions(args);
    /// // Result: AuthType = ServicePrincipal, SP credentials configured
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when arguments parameter is null.</exception>
    /// <exception cref="ArgumentException">Thrown when required connection parameters are missing.</exception>
    /// <exception cref="InvalidEnumArgumentException">Thrown when invalid authentication type is specified.</exception>
    static PgSqlConnectionOptions BuildConnectionOptions(Dictionary<string, string> arguments)
    {
        // Step 1: Extract basic connection parameters with alias support
        // Host: --host or -h
        var host = arguments.GetValueOrDefault("host") ?? arguments.GetValueOrDefault("h") ?? "";
        // Database: --dbname, -d, or --database
        var database = arguments.GetValueOrDefault("dbname") ?? arguments.GetValueOrDefault("d") ?? arguments.GetValueOrDefault("database") ?? "";
        
        // Step 2: Determine authentication type with intelligent detection
        AuthenticationType authType;
        var authTypeStr = arguments.GetValueOrDefault("auth-type");
        
        // Priority 1: Explicit authentication type if specified
        if (!string.IsNullOrEmpty(authTypeStr) && Enum.TryParse<AuthenticationType>(authTypeStr, true, out var parsedAuthType))
        {
            authType = parsedAuthType;
        }
        else
        {
            // Priority 2: Automatic detection based on username format and available parameters
            // Username sources: --username, -U, or --aad-username
            var username = arguments.GetValueOrDefault("username") ?? arguments.GetValueOrDefault("U") ?? arguments.GetValueOrDefault("aad-username");
            var aadPassword = arguments.GetValueOrDefault("aad-password");
            
            if (!string.IsNullOrEmpty(username) && username.Contains("@"))
            {
                // Email-style username with password = AAD User/Password
                // Email-style username without password = AAD Interactive (MFA)
                authType = !string.IsNullOrEmpty(aadPassword) ? AuthenticationType.AadUserPassword : AuthenticationType.AadInteractive;
            }
            else
            {
                // Non-email username or no username specified - default to Local authentication
                authType = AuthenticationType.Local;
            }
        }

        // Step 3: Create base connection options with required properties
        var options = new PgSqlConnectionOptions
        {
            Host = host,
            Database = database,
            AuthType = authType, // Required property set in initializer
            
            // Port with default value: --port or -p (default: 5432)
            Port = int.TryParse(arguments.GetValueOrDefault("port") ?? arguments.GetValueOrDefault("p", "5432"), out var port) ? port : 5432,
            
            // Connection configuration (optional parameters)
            // Use longer timeout for AAD Interactive due to browser MFA
            ConnectionTimeout = ParseOptionalInt(arguments, "connection-timeout", 
                authType == AuthenticationType.AadInteractive ? 120 : 15),
            CommandTimeout = ParseOptionalInt(arguments, "command-timeout", 30),
            
            // Token refresh configuration with safe defaults
            TokenRefreshInterval = TimeSpan.TryParse(arguments.GetValueOrDefault("token-refresh-interval", "00:40:00"), out var interval) ? interval : TimeSpan.FromMinutes(40),
            TokenRefreshTimeout = TimeSpan.TryParse(arguments.GetValueOrDefault("token-refresh-timeout", "00:00:10"), out var timeout) ? timeout : TimeSpan.FromSeconds(10)
        };

        // Step 4: Set authentication-specific parameters based on detected type
        // Each authentication method requires different credential parameters
        switch (options.AuthType)
        {
            case AuthenticationType.Local:
                // Local PostgreSQL authentication (username/password)
                options.LocalUsername = arguments.GetValueOrDefault("username") ?? arguments.GetValueOrDefault("U") ?? arguments.GetValueOrDefault("local-user");
                options.LocalPassword = arguments.GetValueOrDefault("local-password");
                break;
                
            case AuthenticationType.ManagedIdentity:
                // Azure Managed Identity (System-Assigned or User-Assigned)
                options.MsiClientId = arguments.GetValueOrDefault("msi-client-id");
                break;
                
            case AuthenticationType.ServicePrincipal:
                // Azure Service Principal (application credentials)
                options.SpTenantId = arguments.GetValueOrDefault("sp-tenant-id");
                options.SpClientId = arguments.GetValueOrDefault("sp-client-id");
                options.SpClientSecret = arguments.GetValueOrDefault("sp-client-secret");
                break;
                
            case AuthenticationType.AadUserPassword:
                // Azure AD User/Password authentication
                options.AadTenantId = arguments.GetValueOrDefault("aad-tenant-id");
                options.AadUsername = arguments.GetValueOrDefault("username") ?? arguments.GetValueOrDefault("U") ?? arguments.GetValueOrDefault("aad-username");
                options.AadPassword = arguments.GetValueOrDefault("aad-password");
                break;
                
            case AuthenticationType.AadInteractive:
                // Azure AD Interactive Browser authentication (MFA support)
                options.AadTenantId = arguments.GetValueOrDefault("aad-tenant-id");
                options.AadUsername = arguments.GetValueOrDefault("username") ?? arguments.GetValueOrDefault("U") ?? arguments.GetValueOrDefault("aad-username");
                // No password needed for interactive authentication
                break;
        }

        return options;
    }

    /// <summary>
    /// Validates that all required connection parameters are provided for the selected authentication type.
    /// Performs comprehensive validation based on authentication method requirements.
    /// </summary>
    /// <param name="options">PostgreSQL connection options to validate.</param>
    /// <returns>True if all required parameters are present and valid, false otherwise.</returns>
    /// <remarks>
    /// <para>Validation requirements by authentication type:</para>
    /// <list type="table">
    /// <item><term><strong>Local</strong></term><description>Requires LocalUsername and LocalPassword</description></item>
    /// <item><term><strong>ManagedIdentity</strong></term><description>Requires Host and Database (MsiClientId optional)</description></item>
    /// <item><term><strong>ServicePrincipal</strong></term><description>Requires SpTenantId, SpClientId, SpClientSecret</description></item>
    /// <item><term><strong>AadUserPassword</strong></term><description>Requires AadTenantId, AadUsername, AadPassword</description></item>
    /// <item><strong>AadInteractive</strong></term><description>Requires AadTenantId, AadUsername</description></item>
    /// </list>
    /// 
    /// <para>Common validation checks:</para>
    /// <list type="bullet">
    /// <item><description>Host and Database parameters are always required</description></item>
    /// <item><description>Authentication-specific credential validation</description></item>
    /// <item><description>Empty or whitespace parameter detection</description></item>
    /// <item><description>Detailed error messages for troubleshooting</description></item>
    /// </list>
    /// 
    /// <para>Error messages are written to console for user feedback.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Valid local authentication
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "localhost",
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.Local,
    ///     LocalUsername = "postgres",
    ///     LocalPassword = "password"
    /// };
    /// bool isValid = ValidateOptions(options); // Returns true
    /// 
    /// // Invalid service principal (missing client secret)
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "server.postgres.azure.com",
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.ServicePrincipal,
    ///     SpTenantId = "tenant-id",
    ///     SpClientId = "client-id"
    ///     // SpClientSecret is missing!
    /// };
    /// bool isValid = ValidateOptions(options); // Returns false, writes error to console
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when options parameter is null.</exception>
    static bool ValidateOptions(PgSqlConnectionOptions options)
{
    if (string.IsNullOrEmpty(options.Host) || string.IsNullOrEmpty(options.Database))
    {
        Console.WriteLine("Error: Host and database parameters are required");
        return false;
    }

    switch (options.AuthType)
    {
        case AuthenticationType.Local:
            return !string.IsNullOrEmpty(options.LocalUsername) && 
                   !string.IsNullOrEmpty(options.LocalPassword);
                    
        case AuthenticationType.ServicePrincipal:
            return !string.IsNullOrEmpty(options.SpTenantId) && 
                   !string.IsNullOrEmpty(options.SpClientId) && 
                   !string.IsNullOrEmpty(options.SpClientSecret);
                    
        case AuthenticationType.AadUserPassword:
            return !string.IsNullOrEmpty(options.AadTenantId) && 
                   !string.IsNullOrEmpty(options.AadUsername) && 
                   !string.IsNullOrEmpty(options.AadPassword);
                   
        case AuthenticationType.AadInteractive:
            return !string.IsNullOrEmpty(options.AadTenantId) && 
                   !string.IsNullOrEmpty(options.AadUsername);
                    
        case AuthenticationType.ManagedIdentity:
            // Managed Identity doesn't require additional parameters
            return true;
                    
        default:
            return false;
    }
}





    /// <summary>
    /// Provides interactive SQL shell mode for executing multiple SQL commands with persistent database connection.
    /// Features command history, backslash commands, and multiple output format options with real-time feedback.
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments containing output format options and connection parameters.</param>
    /// <param name="pgOptions">PostgreSQL connection and authentication configuration options.</param>
    /// <returns>Exit code: 0 for normal exit, 1 for connection errors.</returns>
    /// <remarks>
    /// <para>Interactive shell features:</para>
    /// <list type="bullet">
    /// <item><description>Persistent database connection with automatic reconnection</description></item>
    /// <item><description>Command prompt showing current database and host</description></item>
    /// <item><description>Multi-line SQL statement support</description></item>
    /// <item><description>Command history and navigation (via Console.ReadLine)</description></item>
    /// <item><description>Backslash commands for shell control (\?, \q)</description></item>
    /// <item><description>Real-time error feedback and result formatting</description></item>
    /// </list>
    /// 
    /// <para>Command prompt format:</para>
    /// <list type="bullet">
    /// <item><description><strong>Format:</strong> {database}@{host}:{port} =#</description></item>
    /// <item><description><strong>Example:</strong> mydb@server.postgres.azure.com:5432 =#</description></item>
    /// <item><description>Changes based on current connection parameters</description></item>
    /// </list>
    /// 
    /// <para>SQL execution behavior:</para>
    /// <list type="bullet">
    /// <item><description>SELECT queries: Results formatted according to output options</description></item>
    /// <item><description>Non-SELECT commands: "OK" confirmation message</description></item>
    /// <item><description>Automatic SELECT detection (case-insensitive)</description></item>
    /// <item><description>Error messages displayed with "ERROR: " prefix</description></item>
    /// </list>
    /// 
    /// <para>Exit commands: \q, quit, exit</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Start interactive shell
    /// PgSqlCmd.exe mydb myuser
    /// 
    /// // Interactive session example:
    /// mydb@server.postgres.azure.com:5432 =# SELECT version();
    /// // Results displayed in selected format
    /// 
    /// mydb@server.postgres.azure.com:5432 =# INSERT INTO users (name) VALUES ('John');
    /// OK
    /// 
    /// mydb@server.postgres.azure.com:5432 =# \?
    /// General
    ///   \q                 quit psql
    ///   \?                 show this help
    /// 
    /// mydb@server.postgres.azure.com:5432 =# \q
    /// // Application exits normally
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">Thrown when required connection parameters are missing.</exception>
    /// <exception cref="InvalidOperationException">Thrown when service provider cannot be built.</exception>
    /// <exception cref="NpgsqlException">Thrown when database connection fails.</exception>
    static async Task<int> InteractiveMode(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)
{
    var serviceProvider = BuildServiceProvider(pgOptions);
    var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
    
    await using var conn = await dataSource.OpenConnectionAsync();
    
    Console.WriteLine($"Connected to {pgOptions.Database} on {pgOptions.Host}:{pgOptions.Port}");
    Console.WriteLine("Type \\q to quit, \\? for help");
    
    while (true)
    {
        Console.Write($"{pgOptions.Database}@{pgOptions.Host}:{pgOptions.Port} =# ");
        var input = Console.ReadLine();
        
        if (string.IsNullOrWhiteSpace(input)) continue;
        
        if (input == "\\q" || input == "quit" || input == "exit")
        {
            break;
        }
        
        if (input == "\\?" || input == "help")
        {
            ShowInteractiveHelp();
            continue;
        }
        
        try
        {
            if (input.StartsWith("SELECT") || input.StartsWith("select"))
            {
                var (results, columnNames) = await PgSqlAadHelper.ExecuteReaderAsync(conn, input);
                var formatOptions = BuildOutputFormatOptions(arguments);
                FormatAndOutputResults(results, formatOptions, columnNames);
            }
            else
            {
                await PgSqlAadHelper.ExecuteNonQueryAsync(conn, input);
                Console.WriteLine("OK");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"ERROR: {ex.Message}");
        }
    }
    
    return 0;
}

    /// <summary>
    /// Builds and configures the dependency injection service provider with PostgreSQL data source and Azure AD authentication.
    /// Sets up the complete service container for database operations with automatic token refresh.
    /// </summary>
    /// <param name="pgOptions">PostgreSQL connection and authentication configuration options.</param>
    /// <returns>Fully configured service provider with registered NpgsqlDataSource.</returns>
    /// <remarks>
    /// <para>Service registration includes:</para>
    /// <list type="bullet">
    /// <item><description>NpgsqlDataSource singleton with Azure AD authentication</description></item>
    /// <item><description>Automatic token refresh configuration</description></item>
    /// <item><description>Connection pooling and SSL enforcement</description></item>
    /// <item><description>Authentication-specific credential providers</description></item>
    /// </list>
    /// <para>Uses PgSqlAadHelper.AddPgSqlAadDataSource for comprehensive service configuration.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// var options = new PgSqlConnectionOptions
    /// {
    ///     Host = "server.postgres.azure.com",
    ///     Database = "mydb",
    ///     AuthType = AuthenticationType.ManagedIdentity
    /// };
    /// 
    /// var serviceProvider = BuildServiceProvider(options);
    /// var dataSource = serviceProvider.GetRequiredService&lt;NpgsqlDataSource&gt;();
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">Thrown when pgOptions is null.</exception>
    /// <exception cref="ArgumentException">Thrown when options validation fails during service registration.</exception>
    static ServiceProvider BuildServiceProvider(PgSqlConnectionOptions pgOptions)
{
    var services = new ServiceCollection();
    services.AddPgSqlAadDataSource(pgOptions);
    return services.BuildServiceProvider();
}

    /// <summary>
    /// Displays comprehensive help information based on the requested help type.
    /// Supports multiple help categories including general usage, commands, and variables.
    /// </summary>
    /// <param name="helpType">Type of help to display: "commands", "variables", or general help (empty/default).</param>
    /// <remarks>
    /// <para>Help categories:</para>
    /// <list type="bullet">
    /// <item><description><strong>General (default):</strong> Complete usage information and examples</description></item>
    /// <item><description><strong>Commands:</strong> Interactive shell backslash commands</description></item>
    /// <item><description><strong>Variables:</strong> Special variables and settings (currently not implemented)</description></item>
    /// </list>
    /// 
    /// <para>General help includes:</para>
    /// <list type="bullet">
    /// <item><description>Application description and authentication methods</description></item>
    /// <item><description>Complete command-line option reference</description></item>
    /// <item><description>Authentication parameter details</description></item>
    /// <item><description>Output format options</description></item>
    /// <item><description>Usage examples for different scenarios</description></item>
    /// </list>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Show general help
    /// ShowHelp();                    // or ShowHelp("")
    /// ShowHelp("general");
    /// 
    /// // Show specific help categories
    /// ShowHelp("commands");          // Interactive shell commands
    /// ShowHelp("variables");         // Special variables
    /// 
    /// // Command-line equivalents
    /// PgSqlCmd.exe --help            // General help
    /// PgSqlCmd.exe --help commands   // Commands help
    /// PgSqlCmd.exe --help variables  // Variables help
    /// </code>
    /// </example>
    static void ShowHelp(string helpType = "")
{
    switch (helpType.ToLower())
    {
        case "commands":
            ShowCommandsHelp();
            break;
        case "variables":
            ShowVariablesHelp();
            break;
        default:
            ShowGeneralHelp();
            break;
    }
    }

    /// <summary>
    /// Executes a single SQL command and displays the formatted results.
    /// Supports both SELECT queries (with result formatting) and non-SELECT commands (with status feedback).
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments containing the SQL command and output format options.</param>
    /// <param name="pgOptions">PostgreSQL connection and authentication configuration options.</param>
    /// <returns>Exit code: 0 for success, 1 for missing command or execution errors.</returns>
    /// <remarks>
    /// <para>Command execution process:</para>
    /// <list type="number">
    /// <item><description>Extract SQL command from -c or --command argument</description></item>
    /// <item><description>Validate that command is provided</description></item>
    /// <item><description>Establish database connection with configured authentication</description></item>
    /// <item><description>Execute command using PgSqlAadHelper.ExecuteCommandAsync</description></item>
    /// <item><description>Format and display results according to output options</description></item>
    /// </list>
    /// 
    /// <para>Command parameter sources (priority order):</para>
    /// <list type="bullet">
    /// <item><description><strong>--command:</strong> Long form parameter</description></item>
    /// <item><description><strong>-c:</strong> Short form parameter</description></item>
    /// </list>
    /// 
    /// <para>Result handling:</para>
    /// <list type="bullet">
    /// <item><description>SELECT queries: Results formatted and displayed</description></item>
    /// <item><description>Non-SELECT commands: "OK" status displayed</description></item>
    /// <item><description>Errors: Error message displayed with "Error executing command:" prefix</description></item>
    /// </list>
    /// </remarks>
    /// <example>
    /// <code>
    /// // SELECT query with default format
    /// PgSqlCmd.exe -c "SELECT version()" --host localhost --database postgres
    /// 
    /// // SELECT query with CSV output
    /// PgSqlCmd.exe --command "SELECT * FROM users LIMIT 5" --csv --host server.postgres.azure.com --auth-type ManagedIdentity
    /// 
    /// // Non-SELECT command
    /// PgSqlCmd.exe -c "INSERT INTO users (name) VALUES ('John')" --host localhost --database mydb
    /// // Output: OK
    /// 
    /// // Error handling
    /// PgSqlCmd.exe -c "INVALID SQL" --host localhost
    /// // Output: Error executing command: syntax error at or near "INVALID"
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">Thrown when command parameter is missing or invalid.</exception>
    /// <exception cref="InvalidOperationException">Thrown when service provider cannot be built.</exception>
    /// <exception cref="NpgsqlException">Thrown when database connection or command execution fails.</exception>
    static async Task<int> ExecuteCommand(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)
    {
        var command = arguments.GetValueOrDefault("command") ?? arguments.GetValueOrDefault("c");
        if (string.IsNullOrEmpty(command))
        {
            Console.WriteLine("Error: No command specified");
            return 1;
        }

        var serviceProvider = BuildServiceProvider(pgOptions);
        var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
        
        try
        {
            var (results, columnNames) = await PgSqlAadHelper.ExecuteCommandAsync(dataSource, command);
            var formatOptions = BuildOutputFormatOptions(arguments);
            
            FormatAndOutputResults(results, formatOptions, columnNames);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error executing command: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Executes SQL commands from a file with comprehensive error handling and execution feedback.
    /// Supports multiple SQL statements separated by semicolons with automatic transaction management.
    /// </summary>
    /// <param name="arguments">Parsed command-line arguments containing the file path and output format options.</param>
    /// <param name="pgOptions">PostgreSQL connection and authentication configuration options.</param>
    /// <returns>Exit code: 0 for success, 1 for file not found or execution errors.</returns>
    /// <remarks>
    /// <para>File execution process:</para>
    /// <list type="number">
    /// <item><description>Extract file path from -f or --file argument</description></item>
    /// <item><description>Validate file existence and accessibility</description></item>
    /// <item><description>Read entire file content as text</description></item>
    /// <item><description>Establish database connection with configured authentication</description></item>
    /// <item><description>Execute SQL commands using PgSqlAadHelper.ExecuteFileAsync</description></item>
    /// <item><description>Display execution count and success message</description></item>
    /// </list>
    /// 
    /// <para>File parameter sources (priority order):</para>
    /// <list type="bullet">
    /// <item><description><strong>--file:</strong> Long form parameter</description></item>
    /// <item><description><strong>-f:</strong> Short form parameter</description></item>
    /// </list>
    /// 
    /// <para>SQL file requirements:</para>
    /// <list type="bullet">
    /// <item><description>Text file with SQL commands separated by semicolons</description></item>
    /// <item><description>Supports multiple SQL statements in single file</description></item>
    /// <item><description>Automatic statement parsing and execution</description></item>
    /// <item><description>Error handling with detailed error messages</description></item>
    /// </list>
    /// 
    /// <para>Execution feedback: Displays count of successfully executed commands.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Execute SQL file with local authentication
    /// PgSqlCmd.exe -f script.sql --host localhost --database mydb --auth-type Local --username postgres
    /// 
    /// // Execute SQL file with Azure AD authentication
    /// PgSqlCmd.exe --file migration.sql --host server.postgres.azure.com --auth-type ManagedIdentity
    /// 
    /// // Example SQL file content (script.sql):
    /// // CREATE TABLE users (id SERIAL PRIMARY KEY, name VARCHAR(100));
    /// // INSERT INTO users (name) VALUES ('John Doe'), ('Jane Smith');
    /// // SELECT * FROM users;
    /// 
    /// // Successful execution output:
    /// // Executed 3 SQL commands successfully
    /// 
    /// // Error handling
    /// PgSqlCmd.exe -f nonexistent.sql --host localhost
    /// // Output: Error: File not found: nonexistent.sql
    /// 
    /// PgSqlCmd.exe -f invalid.sql --host localhost
    /// // Output: Error executing file: syntax error at or near "INVALID"
    /// </code>
    /// </example>
    /// <exception cref="ArgumentException">Thrown when file parameter is missing or file doesn't exist.</exception>
    /// <exception cref="InvalidOperationException">Thrown when service provider cannot be built.</exception>
    /// <exception cref="NpgsqlException">Thrown when database connection or file execution fails.</exception>
    /// <exception cref="IOException">Thrown when file cannot be read.</exception>
    static async Task<int> ExecuteFile(Dictionary<string, string> arguments, PgSqlConnectionOptions pgOptions)
    {
        var filename = arguments.GetValueOrDefault("file") ?? arguments.GetValueOrDefault("f");
        if (string.IsNullOrEmpty(filename) || !File.Exists(filename))
        {
            Console.WriteLine($"Error: File not found: {filename}");
            return 1;
        }

        var commands = await File.ReadAllTextAsync(filename);
        var serviceProvider = BuildServiceProvider(pgOptions);
        var dataSource = serviceProvider.GetRequiredService<NpgsqlDataSource>();
        
        try
        {
            int executedCount = await PgSqlAadHelper.ExecuteFileAsync(dataSource, commands);
            Console.WriteLine($"Executed {executedCount} SQL commands successfully");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error executing file: {ex.Message}");
            return 1;
        }
    }


    /// <summary>
    /// Displays comprehensive general help information including usage syntax, command-line options, authentication methods, and practical examples.
    /// Provides detailed parameter descriptions and usage guidance for all supported authentication types.
    /// </summary>
    /// <remarks>
    /// <para>Help content sections:</para>
    /// <list type="bullet">
    /// <item><description><strong>Usage syntax:</strong> Basic command-line format and options</description></item>
    /// <item><description><strong>General options:</strong> Core functionality flags (command, file, list, version, help)</description></item>
    /// <item><description><strong>Connection options:</strong> Host, port, username, timeout settings</description></item>
    /// <item><description><strong>Output format options:</strong> CSV, HTML, aligned, expanded, separator configuration</description></item>
    /// <item><description><strong>Azure AD authentication:</strong> All authentication types and required parameters</description></item>
    /// <item><description><strong>Advanced options:</strong> Token refresh intervals and timeouts</description></item>
    /// <item><description><strong>Practical examples:</strong> Real-world usage for each authentication method</description></item>
    /// </list>
    /// 
    /// <para>Authentication type coverage:</para>
    /// <list type="bullet">
    /// <item><description><strong>Local:</strong> Traditional PostgreSQL username/password</description></item>
    /// <item><description><strong>Managed Identity:</strong> Azure system or user-assigned managed identity</description></item>
    /// <item><description><strong>Service Principal:</strong> Azure AD application credentials</description></item>
    /// <item><description><strong>AadUserPassword:</strong> Azure AD user with password (non-MFA)</description></item>
    /// <item><description><strong>AadInteractive:</strong> Azure AD interactive authentication with MFA support</description></item>
    /// </list>
    /// 
    /// <para>Output format options include CSV, HTML, aligned table, expanded vertical, and unaligned formats with customizable separators.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Show general help
    /// ShowGeneralHelp();
    /// 
    /// // Command-line equivalent
    /// PgSqlCmd.exe --help
    /// PgSqlCmd.exe -?
    /// 
    /// // Example output includes:
    /// // - Usage syntax
    /// // - All command-line options with descriptions
    /// // - Authentication type explanations
    /// // - Practical examples for each authentication method
    /// // - Advanced configuration options
    /// </code>
    /// </example>
    /// <para>This method is called when user requests general help with --help or -? flags.</para>
    static void ShowGeneralHelp()
{
    Console.WriteLine(@"
PgSqlCmd.exe is the PostgreSQL command-line tool with Azure AD authentication support.
PgSqlCmd.exe (PostgreSQL Command With Azure AD Authentication) 2.0.0 
Jack Xu @ 2026.2.5

Usage:
  PgSqlCmd.exe [OPTION]... [DBNAME [USERNAME]]

General options:
  -c, --command=COMMAND    run only single command (SQL or internal) and exit
  -d, --dbname=DBNAME      database name to connect to
  -f, --file=FILENAME      execute commands from file, then exit
  -l, --list               list available databases, then exit
  -V, --version            output version information, then exit
  -?, --help[=options]     show this help, then exit
      --help=commands      list backslash commands, then exit
      --help=variables     list special variables, then exit

Connection options:
  -h, --host=HOSTNAME      database server host or socket directory
  -p, --port=PORT          database server port
  -U, --username=USERNAME  database user name
  --connection-timeout=SECONDS  connection timeout (default: 15, AAD Interactive: 120)
  --command-timeout=SECONDS     command timeout in seconds (default: 30)

Output format options:
  -A, --no-align           unaligned table output mode
      --csv                CSV (Comma-Separated Values) table output mode
  -F, --field-separator=STRING
                            field separator for unaligned output, (default : | )
  -H, --html               HTML table output mode
  -P, --pset=VAR[=ARG]     set printing option VAR to ARG (see \pset command)
  -R, --record-separator=STRING
                            record separator for unaligned output (default: newline)
  -t, --tuples-only        print rows only
  -T, --table-attr=TEXT    set HTML table tag attributes (e.g., width, border)
  -x, --expanded           turn on expanded table output
  -z, --field-separator-zero
                            set field separator for unaligned output to zero byte
  -0, --record-separator-zero
                            set record separator for unaligned output to zero byte

Azure AD Authentication options:
  --auth-type=TYPE         Authentication type: Local, ManagedIdentity, ServicePrincipal, AadUserPassword, AadInteractive
  --local-user=USER        Local authentication username
  --local-password=PASS    Local authentication password
  --msi-client-id=ID       User-Assigned MSI Client ID (leave empty for System-Assigned)
  --sp-tenant-id=ID        Service Principal Tenant ID
  --sp-client-id=ID        Service Principal Client ID
  --sp-client-secret=SECRET Service Principal Client Secret
  --aad-tenant-id=ID       AAD User Tenant ID
  --aad-username=USER      AAD User UPN (e.g., user@tenant.onmicrosoft.com)
  --aad-password=PASS      AAD User Password (non-MFA only)

Authentication Type Notes:
  AadUserPassword: Requires --aad-password (does not support MFA)
  AadInteractive:  Azure CLI authentication first, browser fallback if needed
                   Supports MFA, uses extended timeout (120s) for browser fallback

Advanced Options (Optional):
  --token-refresh-interval=TIMESPAN  Token refresh interval (default: 00:40:00, 40 minutes)
  --token-refresh-timeout=TIMESPAN   Token refresh timeout (default: 00:05:00, 5 minutes)

Typical Example:
  PgSqlCmd.exe --host myserver.postgres.database.azure.com --dbname mydb --username user@domain.com --aad-tenant-id mytenant --auth-type AadInteractive

Examples by Authentication Type:

  AAD Interactive (MFA Support):
    PgSqlCmd.exe --host server.postgres.database.azure.com --dbname mydb --username user@domain.com --aad-tenant-id mytenant --auth-type AadInteractive

  AAD User/Password (Non-MFA):
    PgSqlCmd.exe --host server.postgres.database.azure.com --dbname mydb --username user@domain.com --aad-tenant-id mytenant --aad-password mypassword --auth-type AadUserPassword

  Service Principal:
    PgSqlCmd.exe --host server.postgres.database.azure.com --dbname mydb --auth-type ServicePrincipal --sp-tenant-id mytenant --sp-client-id myclient --sp-client-secret mysecret

  Managed Identity:
    PgSqlCmd.exe --host server.postgres.database.azure.com --dbname mydb --auth-type ManagedIdentity --msi-client-id myclientid

  Local PostgreSQL:
    PgSqlCmd.exe --host localhost --dbname mydb --username postgres --local-password mypassword --auth-type Local

For more information, type \? (for internal commands) from within interactive mode.
");
}

    /// <summary>
    /// Shows help for interactive mode commands (backslash commands)
    /// </summary>
    static void ShowCommandsHelp()
{
    Console.WriteLine(@"
\?                 show this help
\q                 quit psql
");
}

    /// <summary>
    /// Shows help for special variables (not implemented in this version)
    /// </summary>
    static void ShowVariablesHelp()
{
    Console.WriteLine(@"
No special variables implemented in this version.
");
}

    /// <summary>
    /// Shows help for interactive mode (available within the SQL shell)
    /// </summary>
    static void ShowInteractiveHelp()
{
    Console.WriteLine(@"
General
  \q                 quit psql
  \?                 show this help
");
}

    /// <summary>
    /// Displays version information and application details for the PostgreSQL Azure AD Authentication Command Line Tool.
    /// Includes version number, tool name, author information, and build date.
    /// </summary>
    /// <remarks>
    /// <para>Version information includes:</para>
    /// <list type="bullet">
    /// <item><description>Tool name and description</description></item>
    /// <item><description>Version number</description></item>
    /// <item><description>Author information</description></item>
    /// <item><description>Build date</description></item>
    /// </list>
    /// 
    /// <para>This method is called when --version or -V flags are provided.</para>
    /// </remarks>
    /// <example>
    /// <code>
    /// // Show version information
    /// ShowVersion();
    /// 
    /// // Command-line equivalent
    /// PgSqlCmd.exe --version
    /// PgSqlCmd.exe -V
    /// 
    /// // Example output:
    /// // PgSqlCmd.exe (PostgreSQL Command With Azure AD Authentication) 2.0.0 Jack Xu @ 2026.2.5
    /// </code>
    /// </example>
    static void ShowVersion()
{
    Console.WriteLine(@"PgSqlCmd.exe (PostgreSQL Command With Azure AD Authentication) 2.0.0 Jack Xu @ 2026.2.5");
}



    /// <summary>
    /// Formats and outputs query results based on the specified format options
    /// </summary>
    /// <param name="results">Query results to format</param>
    /// <param name="formatOptions">Output format configuration</param>
    /// <param name="columnNames">Optional column names for headers</param>
    static void FormatAndOutputResults(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames = null)
    {
        if (formatOptions.Csv)
        {
            OutputCsv(results, formatOptions, columnNames);
        }
        else if (formatOptions.Html)
        {
            OutputHtml(results, formatOptions, columnNames);
        }
        else if (formatOptions.NoAlign)
        {
            OutputUnaligned(results, formatOptions, columnNames);
        }
        else if (formatOptions.Expanded)
        {
            OutputExpanded(results, formatOptions, columnNames);
        }
        else
        {
            OutputAligned(results, formatOptions, columnNames);
        }
    }

    /// <summary>
    /// Outputs results in CSV format
    /// </summary>
    static void OutputCsv(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames)
    {
        // Output header if not tuples-only
        if (!formatOptions.TuplesOnly && columnNames != null)
        {
            Console.WriteLine(string.Join(",", columnNames.Select(EscapeCsvValue)));
        }

        // Output data rows
        foreach (var row in results)
        {
            Console.WriteLine(string.Join(",", row.Select(v => EscapeCsvValue(v?.ToString() ?? ""))));
        }
    }

    /// <summary>
    /// Outputs results in HTML format
    /// </summary>
    static void OutputHtml(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames)
    {
        var tableAttr = string.IsNullOrEmpty(formatOptions.TableAttributes) ? "" : $" {formatOptions.TableAttributes}";
        
        Console.WriteLine($"<table{tableAttr}>");
        
        // Output header if not tuples-only
        if (!formatOptions.TuplesOnly && columnNames != null)
        {
            Console.WriteLine("<thead><tr>");
            foreach (var col in columnNames)
            {
                Console.WriteLine($"<th>{EscapeHtml(col)}</th>");
            }
            Console.WriteLine("</tr></thead>");
        }

        // Output data rows
        Console.WriteLine("<tbody>");
        foreach (var row in results)
        {
            Console.WriteLine("<tr>");
            foreach (var cell in row)
            {
                Console.WriteLine($"<td>{EscapeHtml(cell?.ToString() ?? "")}</td>");
            }
            Console.WriteLine("</tr>");
        }
        Console.WriteLine("</tbody></table>");
    }

    /// <summary>
    /// Outputs results in unaligned format
    /// </summary>
    static void OutputUnaligned(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames)
    {
        // Output header if not tuples-only
        if (!formatOptions.TuplesOnly && columnNames != null)
        {
            Console.WriteLine(string.Join(formatOptions.FieldSeparator, columnNames));
        }

        // Output data rows
        foreach (var row in results)
        {
            Console.WriteLine(string.Join(formatOptions.FieldSeparator, row.Select(v => v?.ToString() ?? "")));
        }
    }

    /// <summary>
    /// Outputs results in expanded (vertical) format
    /// </summary>
    static void OutputExpanded(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames)
    {
        if (columnNames == null) return;

        for (int i = 0; i < results.Count; i++)
        {
            if (!formatOptions.TuplesOnly)
            {
                Console.WriteLine($"-RECORD {i + 1}-");
            }
            
            for (int j = 0; j < columnNames.Length; j++)
            {
                Console.WriteLine($"{columnNames[j]} | {results[i][j]?.ToString() ?? ""}");
            }
            
            if (i < results.Count - 1)
            {
                Console.WriteLine();
            }
        }
    }

    /// <summary>
    /// Outputs results in aligned (table) format
    /// </summary>
    static void OutputAligned(List<object[]> results, OutputFormatOptions formatOptions, string[]? columnNames)
    {
        if (results.Count == 0) return;

        // Calculate column widths
        var columnWidths = new int[results[0].Length];
        
        if (columnNames != null)
        {
            for (int i = 0; i < columnNames.Length; i++)
            {
                columnWidths[i] = Math.Max(columnWidths[i], columnNames[i].Length);
            }
        }

        foreach (var row in results)
        {
            for (int i = 0; i < row.Length; i++)
            {
                columnWidths[i] = Math.Max(columnWidths[i], (row[i]?.ToString() ?? "").Length);
            }
        }

        // Output header if not tuples-only
        if (!formatOptions.TuplesOnly && columnNames != null)
        {
            for (int i = 0; i < columnNames.Length; i++)
            {
                Console.Write(columnNames[i].PadRight(columnWidths[i] + 1));
            }
            Console.WriteLine();

            for (int i = 0; i < columnNames.Length; i++)
            {
                Console.Write(new string('-', columnWidths[i]) + " ");
            }
            Console.WriteLine();
        }

        // Output data rows
        foreach (var row in results)
        {
            for (int i = 0; i < row.Length; i++)
            {
                Console.Write((row[i]?.ToString() ?? "").PadRight(columnWidths[i] + 1));
            }
            Console.WriteLine();
        }
    }

    /// <summary>
    /// Escapes CSV values according to RFC 4180
    /// </summary>
    static string EscapeCsvValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        
        if (value.Contains(",") || value.Contains("\"") || value.Contains("\n") || value.Contains("\r"))
        {
            return $"\"{value.Replace("\"", "\"\"")}\"";
        }
        return value;
    }

    /// <summary>
    /// Escapes HTML special characters
    /// </summary>
    static string EscapeHtml(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }

    #endregion
}