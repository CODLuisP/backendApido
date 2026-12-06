-- Conductores de telemetría. Vive en el esquema de DefaultConnection (gts), junto a eventdata:
-- el resumen de conducción cruza ambas por (accountID = codusuario, driverUniqueId = codigo_ibutton).
CREATE TABLE IF NOT EXISTS conductor_telemetria (
  id                INT UNSIGNED NOT NULL AUTO_INCREMENT,
  codusuario        VARCHAR(32)  NOT NULL,              -- mismo valor que eventdata.accountID (p. ej. 'movilbus')
  codigo_ibutton    VARCHAR(16)  NOT NULL,              -- tal como llega en attributes.driverUniqueId
  nombres           VARCHAR(150) NOT NULL,
  apellidos         VARCHAR(120) NOT NULL,
  dni               VARCHAR(20)  NULL,
  telefono          VARCHAR(50)  NULL,
  estado            CHAR(1)      NOT NULL DEFAULT 'A',  -- A = activo, I = inactivo
  puntos            DECIMAL(3,1) NULL,                  -- último puntaje calculado (opcional)
  traccar_driver_id INT          NULL,                  -- id del conductor en Traccar (tc_drivers.id)
  traccar_sync      TINYINT(1)   NOT NULL DEFAULT 0,    -- 0 = pendiente de sincronizar, 1 = sincronizado
  created_at        TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP,
  updated_at        TIMESTAMP    NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (id),
  UNIQUE KEY uq_cuenta_ibutton (codusuario, codigo_ibutton),
  UNIQUE KEY uq_cuenta_dni (codusuario, dni),
  UNIQUE KEY uq_traccar_driver (traccar_driver_id),
  KEY idx_traccar_sync (traccar_sync)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
