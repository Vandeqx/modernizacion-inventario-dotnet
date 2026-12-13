using System;
using System.Data;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace Inventario.Legado
{
    internal static class Program
    {
        private const int Maximo = 1000000000;
        private const string VariableConexion = "LEGACY_ORACLE_CONNECTION_STRING";
        private static readonly Regex FormatoCodigo = new Regex(
            @"\A[A-Z0-9][A-Z0-9._-]{0,31}\z", RegexOptions.CultureInvariant);

        private static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (args.Length == 1 && args[0] == "--help")
            {
                MostrarUso();
                return 0;
            }

            try
            {
                if (args.Length == 1 && args[0] == "listar")
                {
                    using (var conexion = AbrirConexion())
                        ListarProductos(conexion);
                }
                else if (args.Length >= 1 && args.Length <= 2 && args[0] == "movimientos")
                {
                    var codigo = args.Length == 2 ? LeerCodigo(args[1]) : null;
                    using (var conexion = AbrirConexion())
                        ListarMovimientos(conexion, codigo);
                }
                else if (args.Length == 5 && args[0] == "registrar")
                {
                    if (!Guid.TryParseExact(args[1], "D", out var identificador))
                        throw new ArgumentException("La operación debe tener un UUID en formato de 36 caracteres.");

                    var codigo = LeerCodigo(args[2]);
                    var tipo = args[3];
                    if (tipo != "entrada" && tipo != "salida")
                        throw new ArgumentException("El tipo debe ser entrada o salida.");
                    if (!int.TryParse(args[4], NumberStyles.None, CultureInfo.InvariantCulture, out var cantidad) ||
                        cantidad < 1 || cantidad > Maximo)
                    {
                        throw new ArgumentException("La cantidad debe ser un entero entre 1 y 1.000.000.000.");
                    }

                    using (var conexion = AbrirConexion())
                        Registrar(conexion, identificador.ToString("D"), codigo, tipo, cantidad);
                }
                else
                {
                    MostrarUso();
                    return 2;
                }

                return 0;
            }
            catch (ArgumentException error)
            {
                Console.Error.WriteLine(error.Message);
                return 2;
            }
            catch (OracleException error)
            {
                Console.Error.WriteLine(MensajeOracle(error.Number));
                return 1;
            }
        }

        private static OracleConnection AbrirConexion()
        {
            var cadena = Environment.GetEnvironmentVariable(VariableConexion);
            if (string.IsNullOrWhiteSpace(cadena))
                throw new ArgumentException("Define " + VariableConexion + " antes de conectar a Oracle.");

            var conexion = new OracleConnection(cadena);
            try
            {
                conexion.Open();
                return conexion;
            }
            catch
            {
                conexion.Dispose();
                throw;
            }
        }

        private static string LeerCodigo(string texto)
        {
            var codigo = texto.Trim().ToUpperInvariant();
            if (!FormatoCodigo.IsMatch(codigo))
                throw new ArgumentException("El código debe tener entre 1 y 32 caracteres alfanuméricos, puntos, guiones o guiones bajos.");
            return codigo;
        }

        private static void ListarProductos(OracleConnection conexion)
        {
            using (var consulta = conexion.CreateCommand())
            {
                consulta.CommandText = "SELECT CODIGO, NOMBRE, STOCK, MINIMO FROM INV_PRODUCTOS ORDER BY CODIGO";
                using (var filas = consulta.ExecuteReader())
                {
                    Console.WriteLine("Código\tProducto\tStock\tMínimo");
                    while (filas.Read())
                    {
                        Console.WriteLine($"{filas.GetString(0)}\t{filas.GetString(1)}\t{filas.GetInt32(2)}\t{filas.GetInt32(3)}");
                    }
                }
            }
        }

        private static void ListarMovimientos(OracleConnection conexion, string codigo)
        {
            using (var consulta = conexion.CreateCommand())
            {
                consulta.BindByName = true;
                consulta.CommandText =
                    "SELECT OPERACION_ID, CODIGO, TIPO, CANTIDAD, SALDO, FECHA_UTC FROM INV_MOVIMIENTOS";
                if (codigo != null)
                {
                    consulta.CommandText += " WHERE CODIGO = :codigo";
                    consulta.Parameters.Add("codigo", OracleDbType.Varchar2).Value = codigo;
                }
                consulta.CommandText += " ORDER BY FECHA_UTC, OPERACION_ID";

                using (var filas = consulta.ExecuteReader())
                {
                    Console.WriteLine("Operación\tCódigo\tTipo\tCantidad\tSaldo\tFecha UTC");
                    while (filas.Read())
                    {
                        Console.WriteLine($"{filas.GetString(0)}\t{filas.GetString(1)}\t{filas.GetString(2)}" +
                            $"\t{filas.GetInt32(3)}\t{filas.GetInt32(4)}\t{FechaUtc(filas.GetDateTime(5))}");
                    }
                }
            }
        }

        private static void Registrar(OracleConnection conexion, string identificador, string codigo, string tipo, int cantidad)
        {
            using (var transaccion = conexion.BeginTransaction(IsolationLevel.ReadCommitted))
            using (var comando = conexion.CreateCommand())
            {
                comando.BindByName = true;
                comando.CommandType = CommandType.StoredProcedure;
                comando.CommandText = "INV_REGISTRAR_MOVIMIENTO";
                comando.Parameters.Add("p_operacion_id", OracleDbType.Varchar2).Value = identificador;
                comando.Parameters.Add("p_codigo", OracleDbType.Varchar2).Value = codigo;
                comando.Parameters.Add("p_tipo", OracleDbType.Varchar2).Value = tipo;
                comando.Parameters.Add("p_cantidad", OracleDbType.Int32).Value = cantidad;
                var saldo = comando.Parameters.Add("p_saldo", OracleDbType.Decimal, ParameterDirection.Output);
                var fecha = comando.Parameters.Add("p_fecha_utc", OracleDbType.TimeStamp, ParameterDirection.Output);
                var repetida = comando.Parameters.Add("p_repetida", OracleDbType.Decimal, ParameterDirection.Output);

                comando.ExecuteNonQuery();
                var saldoConfirmado = EnteroOracle(saldo.Value);
                var fechaConfirmada = fecha.Value is OracleTimeStamp fechaOracle
                    ? fechaOracle.Value
                    : Convert.ToDateTime(fecha.Value, CultureInfo.InvariantCulture);
                var estado = EnteroOracle(repetida.Value) == 1 ? "Operación ya registrada" : "Movimiento registrado";
                transaccion.Commit();

                Console.WriteLine($"{estado}. Operación {identificador}, saldo {saldoConfirmado}, fecha {FechaUtc(fechaConfirmada)}.");
            }
        }

        private static int EnteroOracle(object valor) => valor is OracleDecimal numero
            ? decimal.ToInt32(numero.Value)
            : Convert.ToInt32(valor, CultureInfo.InvariantCulture);

        private static string FechaUtc(DateTime fecha) =>
            fecha.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture);

        private static string MensajeOracle(int codigo)
        {
            switch (codigo)
            {
                case 20001: return "Los datos del movimiento son inválidos.";
                case 20002: return "No existe el producto indicado.";
                case 20003: return "El stock disponible es insuficiente.";
                case 20004: return "El identificador ya pertenece a otro movimiento.";
                case 20005: return "El saldo supera el máximo permitido.";
                default: return $"Oracle devolvió el error ORA-{codigo:D5}. Comprueba la conexión y el esquema.";
            }
        }

        private static void MostrarUso()
        {
            Console.WriteLine("Inventario.Legado listar");
            Console.WriteLine("Inventario.Legado movimientos [CODIGO]");
            Console.WriteLine("Inventario.Legado registrar UUID CODIGO entrada|salida CANTIDAD");
        }
    }
}
