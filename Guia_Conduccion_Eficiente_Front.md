# Conducción eficiente: guía para el front

Pantalla equivalente a "Conducción eficiente" de Frotcom. Tiene dos vistas (**Clasificar por: Vehículos / Conductores**), un filtro de fechas y una pequeña pantalla de configuración del puntaje.

- **URL base:** `https://do.velsat.pe:2083`
- **Formato:** JSON, nombres en camelCase.
- **Autenticación:** por ahora ninguna (igual que el resto de los controladores de telemetría).
- **`codusuario`:** el código de la cuenta, por ejemplo `movilbus`. Es obligatorio en todas las llamadas.

---

## Cómo se obtienen los datos

Todo se **calcula en el momento de la consulta**, no hay datos guardados aparte:

- Frenadas, aceleraciones, giros y excesos de velocidad salen de los eventos de Traccar.
- Kilometraje, conductor, tiempo de conducción, velocidad de cada evento, ralentí, combustible y RPM salen de los registros del GPS en la base de datos (los recientes y los depurados).
- Por eso cualquier fecha y hora tiene datos, desde que la unidad tiene telemetría instalada (hoy solo `834-d6y950`, desde inicios de diciembre de 2026) y hasta unos **6 meses** atrás.
- La respuesta puede tardar **unos segundos**, más cuanto más largo el rango y más unidades tenga la cuenta. Muestren un indicador de carga y eviten disparar la consulta en cada cambio del filtro: mejor al pulsar "Aplicar".

---

## 1. Filtro de fechas (igual en las dos vistas)

Parámetros de consulta:

| Parámetro | Descripción |
|---|---|
| `codusuario` | Obligatorio. |
| `periodo` | Opcional, por defecto `hoy`. |
| `desde`, `hasta` | Solo con `periodo=personalizado`. Formato `yyyy-MM-ddTHH:mm` (ej. `2026-12-08T02:00`). |
| `placas` | Opcional. Placas separadas por comas para ver solo esas unidades (botón "Filtro"). |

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
- Todas las fechas son **hora de Perú**, con hora y minutos, igual que el rango personalizado de Frotcom. Ejemplo: `desde=2026-12-08T02:00&hasta=2026-12-10T23:59` es del 8 a las 02:00 al 10 a las 23:59, continuo.
- Sin hora, `desde` toma 00:00 y `hasta` toma 23:59:59. Un `hasta` con hora 00:00 también se toma como fin de ese día. Un `hasta` con hora y minutos (por ejemplo `18:00`) incluye todo ese minuto, hasta `18:00:59`.
- Máximo **31 días** por consulta. Si se pasa, responde 400.
- La respuesta repite el rango resuelto en `periodo`, útil para mostrar "del 08/12 al 08/12". Sus fechas vienen **sin zona horaria** (ya son hora de Perú; no las convierta).

---

## 2. Vista "Vehículos"

```
GET /api/conduccioneficiente/vehiculos?codusuario=movilbus&periodo=personalizado&desde=2026-12-08T00:00&hasta=2026-12-08T23:59
```

Respuesta de ejemplo (valores ilustrativos):

```json
{
  "periodo": {
    "tipo": "personalizado",
    "desde": "2026-12-08T00:00:00",
    "hasta": "2026-12-08T23:59:59",
    "desdeUnix": 1796706000,
    "hastaUnix": 1796792399
  },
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
      "frenadasBaja": 6,
      "frenadasAlta": 1,
      "aceleraciones": 0,
      "aceleracionesBaja": 0,
      "aceleracionesAlta": 0,
      "giros": 11,
      "excesos": 0,
      "rpmExcesoSeg": 0,
      "ralentiSeg": 2700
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
| Kilometraje | `km` | Número con 2 decimales y "km". Sale del odómetro del tablero (CAN). |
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

> `ralentiSeg` es el tiempo con la unidad detenida, la ignición encendida y el motor girando (RPM mayor que 0). La ignición aún no está conectada físicamente en los equipos, así que puede haber diferencias hasta que se conecte.

Definiciones: la unidad está **en movimiento** desde 2 km/h. Si el GPS deja de reportar más de 2 minutos, ese hueco no se cuenta como conducción, ralentí ni RPM.

---

## 3. Vista "Conductores"

```
GET /api/conduccioneficiente/conductores?codusuario=movilbus&periodo=ultimos_7_dias
```

Mismos parámetros, más uno opcional:

- `conductores`: códigos iButton separados por comas para ver solo esos conductores. Use `ninguno` para la fila "Ningún conductor".

Respuesta:

```json
{
  "periodo": { "...": "igual que arriba" },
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
      "frenadasBaja": 6,
      "frenadasAlta": 1,
      "aceleraciones": 0,
      "aceleracionesBaja": 0,
      "aceleracionesAlta": 0,
      "giros": 11,
      "excesos": 0,
      "rpmExcesoSeg": 0,
      "ralentiSeg": 2700
    }
  ]
}
```
(Valores ilustrativos.)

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
- El cambio se aplica a **todas las consultas siguientes, de cualquier fecha**, porque todo se calcula al consultar.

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
| 502 | No se pudo consultar Traccar (eventos) | `{ "mensaje": "...", "error": "..." }` |
| 500 | Error en el servidor | `{ "mensaje": "...", "error": "..." }` |

Una cuenta inexistente o sin unidades con telemetría **no da error**: responde 200 con la lista vacía.

---

## 6. Resumen para implementar

1. Pantalla con selector "Clasificar por" (vehículos / conductores) y el filtro de fechas; ambos llaman con los mismos parámetros.
2. Tabla con las columnas de la sección 2 o 3 según la vista.
3. Convertir `tiempoConduccionSeg` a `hh:mm` y mostrar "—" cuando `puntos` o `consumoMedioKmGal` sean `null`.
4. Pantalla de configuración del puntaje con `GET` y `PUT` de la sección 4.
5. Mostrar un indicador de carga: cada consulta se calcula en el momento y puede tardar unos segundos.
