-- Tablas para el Resumen de Telemetría (mantenimientos y configuración de unidades).
-- Se ejecuta una vez, a mano, sobre el esquema gts (MySQL 5.6). La aplicación nunca lo ejecuta.
USE gts;

CREATE TABLE IF NOT EXISTS telemetria_mantenimiento (
    id            INT           NOT NULL AUTO_INCREMENT,
    accountID     VARCHAR(32)   NOT NULL,
    deviceID      VARCHAR(32)   NOT NULL,
    servicio      VARCHAR(100)  NOT NULL,
    cada_km       DECIMAL(10,1) NULL,
    ultimo_km     DECIMAL(10,1) NULL,
    cada_horas    DECIMAL(10,1) NULL,
    ultimo_horas  DECIMAL(10,1) NULL,
    ultima_fecha  DATE          NULL,
    observacion   VARCHAR(250)  NULL,
    PRIMARY KEY (id),
    KEY ix_mant_cuenta (accountID, deviceID)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS telemetria_unidad_config (
    accountID             VARCHAR(32)  NOT NULL,
    deviceID              VARCHAR(32)  NOT NULL,
    capacidad_tanque_gal  DECIMAL(7,2) NULL,
    meta_km_gal           DECIMAL(6,2) NULL,
    PRIMARY KEY (accountID, deviceID)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE IF NOT EXISTS telemetria_cuenta_config (
    accountID     VARCHAR(32)  NOT NULL,
    precio_galon  DECIMAL(6,2) NULL,
    PRIMARY KEY (accountID)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
