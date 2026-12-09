# Conducción eficiente: guía para el front

Pantalla equivalente a "Conducción eficiente" de Frotcom. Tiene dos vistas (**Clasificar por: Vehículos / Conductores**), un filtro de fechas y una pequeña pantalla de configuración del puntaje.

- **URL base:** `https://do.velsat.pe:2083`
- **Formato:** JSON, nombres en camelCase.
- **Autenticación:** por ahora ninguna (igual que el resto de los controladores de telemetría).
- **`codusuario`:** el código de la cuenta, por ejemplo `movilbus`. Es obligatorio en todas las llamadas.

---

## Aviso importante: datos de prueba

El proceso que calcula el resumen **está apagado a propósito** en el servidor. Por eso **no hay datos actuales**: hoy solo existe el resumen del **8 de diciembre de 2026**, de la unidad `834-d6y950` de `movilbus`.

- Para ver algo en pantalla hay que usar `periodo=personalizado&desde=2026-12-08&hasta=2026-12-08`.
- Con `hoy`, `ayer`, etc. las unidades salen con valores en cero (y `puntos: null`).
- Esa unidad aún no tiene conductor con iButton, así que en la vista de conductores solo aparecerá la fila "Ningún conductor".
- Cuando quieran datos actuales, avisen a backend y se enciende el proceso. A partir de entonces se recalcula **hoy cada 15 minutos** y los días pasados quedan cerrados. No hay que cambiar nada en el front.

---

## 1. Filtro de fechas (igual en las dos vistas)

Parámetros de consulta:

| Parámetro | Descripción |
|---|---|
| `codusuario` | Obligatorio. |
| `periodo` | Opcional, por defecto `hoy`. |
| `desde`, `hasta` | Solo con `periodo=personalizado`. Formato `yyyy-MM-dd`. |

Valores de `periodo`, tal como en el filtro de Frotcom:

| Valor | Etiqueta |
|---|---|
| `hoy` | Hoy |
| `ayer` | Ayer |
| `esta_semana` | Esta semana (desde el lunes) |
| `ultima_semana` | Última semana |
| `ultimos_7_dias` | Últimos 7 días |
| `ultimos_30_dias` | Últimos 30 días |
| `este_mes` | Este mes |
| `ultimo_mes` | Último mes |
| `personalizado` | Rango personalizado |

Reglas:
- Todas las fechas son **hora de Perú**. El resumen se guarda por día, así que el rango se toma por días completos (la hora de `desde`/`hasta` se ignora).
- Máximo **31 días** por consulta. Si se pasa, responde 400.
- La respuesta repite el rango resuelto en `periodo`, útil para mostrar "del 08/12 al 08/12". Sus fechas vienen **sin zona horaria** (ya son hora de Perú; no las convierta).

---

## 2. Vista "Vehículos"

```
GET /api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=personalizado&desde=2026-12-08&hasta=2026-12-08
```

Respuesta de ejemplo (datos reales del 8 de diciembre):

```json
{
  "periodo": {
    "tipo": "personalizado",
    "desde": "2026-12-08T00:00:00",
    "hasta": "2026-12-08T23:59:59",
    "desdeUnix": 1796706000,
    "hastaUnix": 1796792399
  },
  "ultimaActualizacion": "2026-12-09T11:43:08",
  "vehiculos": [
    {
      "placa": "834-d6y950",
      "conductores": [],
      "sinConductor": true,
      "puntos": 0,
      "km": 102.97,
      "tiempoConduccionSeg": 17501,
      "consumoMedioKmGal": 8.64,
      "frenadas": 7,
      "frenadasBaja": 7,
      "frenadasAlta": 0,
      "aceleraciones": 0,
      "aceleracionesBaja": 0,
      "aceleracionesAlta": 0,
      "giros": 11,
      "excesos": 0,
      "rpmExcesoSeg": 0,
      "ralentiSeg": 44108
    }
  ]
}
```

Una fila por vehículo con telemetría de la cuenta, **aunque no haya tenido actividad** en el período (en ese caso: valores en 0 y `puntos`/`consumoMedioKmGal` en `null`).

### Cómo mostrar cada columna

| Columna de la pantalla | Campo | Cómo mostrarlo |
|---|---|---|
| Vehículo | `placa` | Texto. |
| Conductores | `conductores`, `sinConductor` | Ver abajo. |
| Puntos de conducción | `puntos` | De 0 a 10 con un decimal. `null` → mostrar "—" (menos de los km mínimos). |
| Kilometraje | `km` | Número con 2 decimales y "km". |
| Tiempo de conducción | `tiempoConduccionSeg` | Está en **segundos**: convertir a `hh:mm` (17501 → 4:51). |
| Consumo medio | `consumoMedioKmGal` | Km por galón con 2 decimales. `null` → "—" (sin datos de combustible). |

**Columna Conductores:**
- Cada elemento de `conductores` trae `nombre` (si el iButton está registrado) o solo `codigoIbutton` (si no está registrado: `registrado: false`; mostrar el código).
- Vienen ordenados: primero el que más kilómetros manejó.
- Si `sinConductor` es `true`, agregar también "Ningún conductor". Pasa cuando hubo actividad sin iButton **o** cuando el vehículo no tuvo actividad.

**Vista detallada** (columnas de la segunda captura de Frotcom):

| Columna | Campo | Nota |
|---|---|---|
| Aceleración a baja velocidad | `aceleracionesBaja` | Aceleraciones bruscas por debajo de la velocidad alta. |
| Aceleración a alta velocidad | `aceleracionesAlta` | Aceleraciones bruscas a la velocidad alta o más. |
| Desaceleración a baja velocidad | `frenadasBaja` | Frenadas bruscas por debajo de la velocidad alta. |
| Desaceleración a alta velocidad | `frenadasAlta` | Frenadas bruscas a la velocidad alta o más. |
| Giros bruscos | `giros` | Cantidad. |
| RPM (exceso de revoluciones) | `rpmExcesoSeg` | **Segundos** con las RPM sobre el máximo configurado; convertir a minutos o `hh:mm`. |
| Exceso de velocidad | `excesos` | Cantidad. |
| Ralentí | `ralentiSeg` | Ver la advertencia de abajo. |
| Control crucero | (aún no disponible) | Pendiente: falta confirmar el dato del equipo. |

- `aceleraciones` y `frenadas` son los **totales** (baja + alta). El límite entre baja y alta velocidad se configura en la sección 4 (`velAltaKmh`).
- Si de un evento no se puede saber la velocidad, cuenta como baja velocidad.

> `ralentiSeg` **no es fiable todavía**: la ignición aún no está conectada físicamente en los equipos y el valor sale inflado (por ejemplo 12 horas en un día). Recomendamos no mostrarlo por ahora.

`ultimaActualizacion` (hora de Perú) indica cuándo se calcularon por última vez los datos del período. Útil para un texto tipo "Actualizado a las 11:43". Es `null` si aún no hay datos.

---

## 3. Vista "Conductores"

```
GET /api/conduccioneficiente/conductores?codusuario=movilbus&periodo=ultimos_7_dias
```

Mismos parámetros. Respuesta:

```json
{
  "periodo": { "...": "igual que arriba" },
  "ultimaActualizacion": "2026-12-09T11:43:08",
  "conductores": [
    {
      "id": 3,
      "codigoIbutton": "6B0000010C0EBD01",
      "nombre": "Diego Guevara",
      "registrado": true,
      "sinConductor": false,
      "placas": ["834-d6y950"],
      "puntos": 8.5,
      "km": 120.4,
      "tiempoConduccionSeg": 14400,
      "consumoMedioKmGal": 9.1,
      "frenadas": 2,
      "frenadasBaja": 2,
      "frenadasAlta": 0,
      "aceleraciones": 0,
      "aceleracionesBaja": 0,
      "aceleracionesAlta": 0,
      "giros": 1,
      "excesos": 0,
      "rpmExcesoSeg": 0,
      "ralentiSeg": 0
    },
    {
      "id": null,
      "codigoIbutton": "",
      "nombre": null,
      "registrado": false,
      "sinConductor": true,
      "placas": ["834-d6y950"],
      "puntos": 0,
      "km": 102.97,
      "tiempoConduccionSeg": 17501,
      "consumoMedioKmGal": 8.64,
      "frenadas": 7,
      "frenadasBaja": 7,
      "frenadasAlta": 0,
      "aceleraciones": 0,
      "aceleracionesBaja": 0,
      "aceleracionesAlta": 0,
      "giros": 11,
      "excesos": 0,
      "rpmExcesoSeg": 0,
      "ralentiSeg": 44108
    }
  ]
}
```
(El primer conductor es solo ilustrativo: hoy no hay datos con iButton.)

- Solo salen los conductores **con actividad** en el período.
- Orden: conductores por nombre; los iButton no registrados por su código; **"Ningún conductor" siempre al final** (`sinConductor: true`, `nombre: null`; ponerle la etiqueta en el front).
- `registrado: false` con `codigoIbutton` lleno: la llave se leyó pero no está dada de alta en la lista de conductores. Mostrar el código en lugar del nombre.
- `placas`: unidades que manejó en el período.
- Las columnas se muestran igual que en la vista de vehículos.

---

## 4. Configuración del puntaje

Los puntos **parten de 10** y se descuentan según cómo manejó, **por cada 100 km recorridos**. Cada cuenta puede ajustar cuántos puntos descuenta cada tipo de evento.

```
GET /api/conduccioneficiente/configuracion?codusuario=movilbus
```
```json
{
  "ptsFrenada": 1.0,
  "ptsAceleracion": 0.5,
  "ptsGiro": 0.75,
  "ptsExceso": 1.0,
  "velAltaKmh": 50,
  "rpmMax": 2500,
  "kmMinimo": 10
}
```
Si la cuenta nunca la configuró, devuelve estos valores por defecto (los puntos de la fórmula, 50 km/h y 2500 RPM).

```
PUT /api/conduccioneficiente/configuracion?codusuario=movilbus
Content-Type: application/json

{ "ptsFrenada": 1.0, "ptsAceleracion": 0.5, "ptsGiro": 0.75, "ptsExceso": 1.0, "velAltaKmh": 50, "rpmMax": 2500, "kmMinimo": 10 }
```
- Reemplaza **toda** la configuración: enviar siempre los siete campos.
- `ptsFrenada`, `ptsAceleracion`, `ptsGiro`, `ptsExceso`: entre 0 y 10.
- `velAltaKmh`: entre 1 y 250. Desde esta velocidad, una frenada o aceleración brusca cuenta "a alta velocidad".
- `rpmMax`: entre 500 y 10000. Por encima de estas RPM se acumula tiempo de exceso de revoluciones.
- `kmMinimo`: entre 0 y 1000. Con menos kilómetros que esto en el período, `puntos` sale `null`.
- Responde 200 con la configuración guardada.
- **Los puntos y los km mínimos** se aplican también a los días pasados: se calculan al consultar. En cambio, `velAltaKmh` y `rpmMax` **solo afectan a los cálculos nuevos** (la separación por velocidad y las RPM se guardan al calcular cada día).

Texto sugerido para el formulario:

| Campo | Etiqueta |
|---|---|
| `ptsFrenada` | Puntos que descuenta cada frenada brusca (por 100 km) |
| `ptsAceleracion` | Puntos que descuenta cada aceleración brusca (por 100 km) |
| `ptsGiro` | Puntos que descuenta cada giro brusco (por 100 km) |
| `ptsExceso` | Puntos que descuenta cada exceso de velocidad (por 100 km) |
| `velAltaKmh` | Velocidad (km/h) desde la que una frenada o aceleración cuenta como "a alta velocidad" |
| `rpmMax` | RPM máximas permitidas |
| `kmMinimo` | Kilómetros mínimos para calcular el puntaje |

**Cómo se calcula (para explicarlo al usuario):**

```
descuento = (frenadas × ptsFrenada + aceleraciones × ptsAceleracion
           + giros × ptsGiro + excesos × ptsExceso) × 100 ÷ km
puntos = 10 − descuento      (nunca menos de 0 ni más de 10)
```

La separación en baja y alta velocidad es informativa: **ambas descuentan igual**. Con los valores por defecto, 1 frenada en 100 km descuenta 1 punto; en 50 km, 2 puntos; en 200 km, 0,5. El cálculo siempre suma los eventos y los kilómetros de **todo el período** antes de dividir.

---

## 5. Errores

| Código | Cuándo | Cuerpo |
|---|---|---|
| 400 | Falta `codusuario`, período no válido, fecha mal escrita, rango mayor a 31 días, valores fuera de rango en el PUT | `{ "mensaje": "..." }` (mostrar el mensaje) |
| 500 | Error en el servidor | `{ "mensaje": "...", "error": "..." }` |

Una cuenta inexistente o sin unidades con telemetría **no da error**: responde 200 con la lista vacía.

---

## 6. Resumen para implementar

1. Pantalla con selector "Clasificar por" (vehículos / conductores) y el filtro de fechas; ambos llaman con los mismos parámetros.
2. Tabla con las columnas de la sección 2 o 3 según la vista.
3. Convertir `tiempoConduccionSeg` a `hh:mm` y mostrar "—" cuando `puntos` o `consumoMedioKmGal` sean `null`.
4. Pantalla de configuración del puntaje con `GET` y `PUT` de la sección 4.
5. No usar ni mostrar el endpoint `POST .../recalcular`: es solo para uso interno de backend.
