using Dapper;
using System.Data;
using VelsatBackendAPI.Model.Administracion;

namespace VelsatBackendAPI.Data.Repositories
{
    public class AdminRepository : IAdminRepository
    {
        private readonly IDbConnection _defaultConnection; IDbTransaction _defaultTransaction;

        public AdminRepository(IDbConnection defaultconnection, IDbTransaction defaulttransaction)
        {
            _defaultConnection = defaultconnection;
            _defaultTransaction = defaulttransaction;
        }

        public async Task<IEnumerable<Usuarioadmin>> GetAllUsers()
        {
            var sql = @"SELECT accountID, password, contactPhone, contactEmail, description, creationTime, isActive, ruc from usuarios WHERE isActive = 1";

            var resultado = await _defaultConnection.QueryAsync<Usuarioadmin>(sql, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> UpdateUser(Usuarioadmin usuario)
        {
            var sql = @"UPDATE usuarios SET password = @Password, contactPhone = @ContactPhone, contactEmail = @ContactEmail, description = @Description, ruc = @Ruc WHERE accountID = @AccountID";

            var resultado = await _defaultConnection.ExecuteAsync(sql, usuario, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> DeleteUser(string accountID)
        {
            var sql = @"UPDATE usuarios SET isActive = 0 WHERE accountID = @AccountID";

            var parametros = new { AccountID = accountID };

            var resultado = await _defaultConnection.ExecuteAsync(sql, parametros, transaction: _defaultTransaction);
            return resultado;
        }

        public async Task<int> InsertUser(Usuarioadmin usuario)
        {
            // Obtener timestamp Unix en hora de Perú (UTC-5)
            var peruTime = DateTime.UtcNow.AddHours(-5);
            var unixTimestamp = ((DateTimeOffset)peruTime).ToUnixTimeSeconds();

            // Asignar valores por defecto
            usuario.CreationTime = (int)unixTimestamp;
            usuario.IsActive = true; // Dapper lo convertirá a 1 en MySQL

            // 1. Insertar usuario
            var sqlUsuario = @"INSERT INTO usuarios 
                (accountID, password, contactPhone, contactEmail, description, creationTime, isActive, ruc) 
                VALUES 
                (@AccountID, @Password, @ContactPhone, @ContactEmail, @Description, @CreationTime, @IsActive, @Ruc)";

            var resultado = await _defaultConnection.ExecuteAsync(sqlUsuario, usuario, transaction: _defaultTransaction);

            // 2. Insertar en serverprueba
            var sqlServerPrueba = @"INSERT INTO serverprueba (loginusu, servidor, tipo) 
                            VALUES (@AccountID, 'https://do.velsat.pe:2083', 'n')";

            await _defaultConnection.ExecuteAsync(sqlServerPrueba, new { AccountID = usuario.AccountID }, transaction: _defaultTransaction);

            // 3. Insertar en servermobile
            var sqlServerMobile = @"INSERT INTO servermobile (loginusu, servidor, tipo) 
                            VALUES (@AccountID, 'https://velsat.pe:2087', 'cliente')";

            await _defaultConnection.ExecuteAsync(sqlServerMobile, new { AccountID = usuario.AccountID }, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<IEnumerable<Deviceuser>> GetSubUsers()
        {
            var sql = @"SELECT id, UserId, DeviceName, Status, DeviceID from deviceuser WHERE status = '1'";

            var resultado = await _defaultConnection.QueryAsync<Deviceuser>(sql, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> InsertSubUser(Deviceuser usuario)
        {
            var sql = @"INSERT INTO deviceuser (id, UserId, DeviceName, Status, DeviceID) VALUES (@Id, @UserId, @DeviceName, '1', @DeviceID)";

            var resultado = await _defaultConnection.ExecuteAsync(sql, usuario, transaction: _defaultTransaction);
            return resultado;
        }

        public async Task<int> UpdateSubUser(Deviceuser usuario)
        {
            var sql = @"UPDATE deviceuser SET UserID = @UserId, DeviceName = @DeviceName, deviceID = @DeviceID WHERE id = @Id";

            var resultado = await _defaultConnection.ExecuteAsync(sql, usuario, transaction: _defaultTransaction);
            return resultado;
        }

        public async Task<int> DeleteSubUser(string id)
        {
            var sql = @"UPDATE deviceuser SET status = '0' WHERE id = @Id";

            var parametros = new { Id = id };

            var resultado = await _defaultConnection.ExecuteAsync(sql, parametros, transaction: _defaultTransaction);
            return resultado;
        }

        public async Task<IEnumerable<DeviceAdmin>> GetDevices()
        {
            var sql = @"SELECT deviceID, accountID, equipmentType, uniqueID, deviceCode, simPhoneNumber, imeiNumber, habilitada from device order by accountID";

            var resultado = await _defaultConnection.QueryAsync<DeviceAdmin>(sql, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> UpdateDevice(DeviceAdmin device, string oldDeviceID, string oldAccountID)
        {
            var sql = @"UPDATE device SET deviceID = @DeviceID, accountID = @AccountID, equipmentType = @EquipmentType, uniqueID = @UniqueID, deviceCode = @DeviceCode, simPhoneNumber = @SimPhoneNumber, imeiNumber = @ImeiNumber WHERE deviceID = @OldDeviceID AND accountID = @OldAccountID";

            var resultado = await _defaultConnection.ExecuteAsync(sql, new
            {
                device.DeviceID,
                device.AccountID,
                device.EquipmentType,
                device.UniqueID,
                device.DeviceCode,
                device.SimPhoneNumber,
                device.ImeiNumber,
                OldDeviceID = oldDeviceID,
                OldAccountID = oldAccountID
            }, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> InsertDevice(DeviceAdmin device)
        {
            var sql = @"INSERT INTO device (deviceID, accountID, equipmentType, uniqueID, deviceCode, simPhoneNumber, imeiNumber, habilitada) 
                VALUES (@DeviceID, @AccountID, @EquipmentType, @UniqueID, @DeviceCode, @SimPhoneNumber, @ImeiNumber, '1')";

            var resultado = await _defaultConnection.ExecuteAsync(sql, device, transaction: _defaultTransaction);
            return resultado;
        }

        public async Task<int> DeleteDevice(string deviceID, string accountID)
        {
            var sql = @"DELETE FROM device WHERE deviceID = @DeviceID AND accountID = @AccountID";

            var resultado = await _defaultConnection.ExecuteAsync(sql,
                new { DeviceID = deviceID, AccountID = accountID },
                transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<IEnumerable<ConexDevice>> GetConexDesconex()
        {
            var sql = @"SELECT deviceID, accountID, lastValidSpeed, lastGPSTimestamp, deviceCode, imeiNumber, lastValidLatitude, lastValidLongitude, deviceTIme FROM device ORDER BY accountID";

            var resultado = await _defaultConnection.QueryAsync<ConexDevice>(sql, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<IEnumerable<DeviceSutran>> GetUnidadesSutran()
        {
            var sql = @"SELECT accountID, deviceID FROM device WHERE sutran = '1'";

            var resultado = await _defaultConnection.QueryAsync<DeviceSutran>(sql, transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<int> HabilitarSutran(string accountID, string deviceID, char valor)
        {
            var sql = @"UPDATE device SET sutran = @Valor WHERE accountID = @AccountID AND deviceID = @DeviceID";

            var resultado = await _defaultConnection.ExecuteAsync(sql,
                new { Valor = valor, AccountID = accountID, DeviceID = deviceID },
                transaction: _defaultTransaction);

            return resultado;
        }

        public async Task<IEnumerable<AuditoriaSutran>> GetUltimosRegistrosAuditoriaSutran(string accountID, string deviceID)
        {
            var sql = @"SELECT id, accountID, deviceID, fecharegistro, lastenvio, lastrespuesta
                        FROM auditoriasutran
                        WHERE accountID = @AccountID AND deviceID = @DeviceID
                        ORDER BY fecharegistro DESC
                        LIMIT 5";

            var resultado = await _defaultConnection.QueryAsync<AuditoriaSutran>(sql,
                new { AccountID = accountID, DeviceID = deviceID },
                transaction: _defaultTransaction);

            return resultado;
        }

        public async Task RegistrarAuditoria(string usuario, string modulo, string accion, string entidad, string detalle)
        {
            var peruTime = DateTime.UtcNow.AddHours(-5);

            var sql = @"INSERT INTO auditoria_general (usuario, modulo, accion, entidad, detalle, fecharegistro)
                        VALUES (@Usuario, @Modulo, @Accion, @Entidad, @Detalle, @Fecharegistro)";

            await _defaultConnection.ExecuteAsync(sql, new
            {
                Usuario = string.IsNullOrWhiteSpace(usuario) ? "desconocido" : usuario,
                Modulo = modulo,
                Accion = accion,
                Entidad = entidad,
                Detalle = detalle,
                Fecharegistro = peruTime
            }, transaction: _defaultTransaction);
        }

        public async Task<IEnumerable<AuditoriaGeneral>> GetAuditoriaGeneral(int limit, string modulo, string usuario)
        {
            var sql = @"SELECT id, usuario, modulo, accion, entidad, detalle, fecharegistro
                        FROM auditoria_general
                        WHERE (@Modulo IS NULL OR modulo = @Modulo)
                          AND (@Usuario IS NULL OR usuario = @Usuario)
                        ORDER BY fecharegistro DESC
                        LIMIT @Limit";

            var resultado = await _defaultConnection.QueryAsync<AuditoriaGeneral>(sql,
                new
                {
                    Limit = limit,
                    Modulo = string.IsNullOrWhiteSpace(modulo) ? null : modulo,
                    Usuario = string.IsNullOrWhiteSpace(usuario) ? null : usuario
                },
                transaction: _defaultTransaction);

            return resultado;
        }

        // La tabla nunca viene del cliente: solo se aceptan estos dos nombres.
        private static string TablaRedir(string tabla) => tabla switch
        {
            "serverprueba" => "serverprueba",
            "servermobile" => "servermobile",
            _ => throw new ArgumentException("Tabla de redirección no válida")
        };

        public async Task<IEnumerable<RedirUsuario>> GetRedirByLogin(string tabla, string loginusu)
        {
            var sql = $"SELECT id, loginusu, servidor, tipo FROM {TablaRedir(tabla)} WHERE loginusu = @Loginusu ORDER BY id";

            return await _defaultConnection.QueryAsync<RedirUsuario>(sql, new { Loginusu = loginusu }, transaction: _defaultTransaction);
        }

        public async Task<int> InsertRedir(string tabla, RedirUsuario redir)
        {
            var sql = $"INSERT INTO {TablaRedir(tabla)} (loginusu, servidor, tipo) VALUES (@Loginusu, @Servidor, @Tipo); SELECT LAST_INSERT_ID();";

            redir.Id = await _defaultConnection.ExecuteScalarAsync<int>(sql, redir, transaction: _defaultTransaction);
            return redir.Id;
        }

        public async Task<int> UpdateRedir(string tabla, RedirUsuario redir)
        {
            var sql = $"UPDATE {TablaRedir(tabla)} SET loginusu = @Loginusu, servidor = @Servidor, tipo = @Tipo WHERE id = @Id";

            return await _defaultConnection.ExecuteAsync(sql, redir, transaction: _defaultTransaction);
        }

        public async Task<int> DeleteRedir(string tabla, int id)
        {
            var sql = $"DELETE FROM {TablaRedir(tabla)} WHERE id = @Id";

            return await _defaultConnection.ExecuteAsync(sql, new { Id = id }, transaction: _defaultTransaction);
        }
    }
}
