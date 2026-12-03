# OrionID (Impinj R700 Y R420)

Middleware para la gestión, monitoreo y lectura de etiquetas RFID mediante lectores **Impinj (R420 / R220)**. Puede ejecutarse en modo consola o instalarse como **Servicio de Windows**, ofreciendo un dashboard web integrado y una API REST para el control de hardware y consulta de lecturas.

#Versiones
* La rama main: tiene la versión base simplificada del middleware para Impinj R420
* La rama ImpinjR700 : tiene la versión mas completa del middleware para el lector Impinj R700
* La rama ImpinjR420: tiene la versión mas completa del middleware para el lector Impinj R420

## Características principales

* **Monitoreo de lectores:** Visualización en tiempo real del estado (`Online` / `Offline`), dirección IP y marca de tiempo de la última lectura, con reconexión automática ante desconexiones.
* **Control individual de antenas:** Activación/desactivación y ajuste por puerto de potencia de transmisión (**TX**: `+10.0` a `+32.5 dBm`, estándar `+20.0` / `+30.0 dBm`) y sensibilidad de recepción (**RX**: `-30` a `-80 dBm`, estándar `-70 dBm`).
* **Logs y niveles en caliente:** Monitoreo en tiempo real (actualización cada 1 segundo) y cambio dinámico del nivel de detalle (`Verbose`, `Debug`, `Information`, `Warning`, `Error`, `Fatal`) sin necesidad de reiniciar el servicio.
* **Persistencia de datos:** Almacenamiento de lecturas en la tabla `Lector` (`id`, `RFID`, `date`, `antenna`, `ip_lector`).

## Configuración

Los parámetros del middleware se ajustan sin recompilar dentro del archivo `appsettings.json` ubicado en la carpeta `Publish`.

## Autenticación de la API

Todas las peticiones a los endpoints de la API requieren autenticación mediante API Key en el encabezado HTTP:

* **Header:** `X-API-KEY`
* **Value:** Contraseña configurada en `appsettings.json`

## Endpoints principales

| Método | Ruta | Descripción |
| :--- | :--- | :--- |
| `GET` | `/` | Interfaz web (dashboard con estado de lectores y logs). |
| `GET` | `/api/info` | Información básica del servicio (nombre, versión y hora actual). |
| `GET` | `/api/health` | Verificación de estado del proceso (`OK`). |
| `GET` | `/api/readers` | Estado actual de los lectores configurados. |
| `GET` | `/api/readers/{readerip}/antennas` | Estado, potencia y sensibilidad de las antenas de un lector. |
| `POST` | `/api/readers/{readerip}/antenas/{portNumber}` | Configura los parámetros de una antena específica. |
| `GET` | `/api/tags` | Lista de lecturas registradas (admite filtros opcionales). |
| `GET` | `/api/tags/{tag}` | Historial de lecturas de un EPC específico. |
| `GET` | `/api/logs?lines=N` | Devuelve las últimas `N` líneas de log en texto plano. |
| `GET` | `/api/logging/level` | Muestra el nivel de logging activo. |
| `POST` | `/api/logging/level/{level}` | Cambia el nivel de logging en caliente. |
