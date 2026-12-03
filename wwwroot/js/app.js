let apiKey = "";
// Mantiene los mismos valores de respaldo que usa el backend si faltara una antena en la respuesta.
const DEFAULT_RX_SENSITIVITY_IN_DBM = -80;
const DEFAULT_TX_POWER_IN_DBM = 30.0;
// Amplia el rango para respetar sensibilidades configuradas desde appsettings.json.
const MIN_RX_SENSITIVITY_IN_DBM = -90;
const MAX_RX_SENSITIVITY_IN_DBM = -30;
const MIN_TX_POWER_IN_DBM = 10.0;
const MAX_TX_POWER_IN_DBM = 33.0;
const TX_POWER_STEP_IN_DBM = 0.25;

// Inicializa el dashboard y arranca los refrescos periódicos.
async function initApp() {
    try {
        const res = await fetch("/api/config");
        if (!res.ok) throw new Error("No fue posible cargar la configuracion");

        const data = await res.json();
        apiKey = data.apikey;

        loadStatus();
        loadLogs();
        loadTags();
        refreshLogLevelLabel();
        actualizarReloj();

        setInterval(() => {
            if (!isEditingAntennaControls()) {
                loadStatus();
            }
        }, 3000);

        setInterval(loadLogs, 5000);
        setInterval(refreshLogLevelLabel, 10000);
        setInterval(loadTags, 6000);
        setInterval(actualizarReloj, 1000);
    } catch (e) {
        console.log("error inesperado: " + e);
        const errorBox = document.getElementById("error-box");
        if (errorBox) {
            errorBox.innerHTML = `
                <div class="alert alert-danger text-center custom-alert" role="alert">
                    <strong>Error fatal:</strong> No se pudo conectar con el servicio para obtener autorizacion.
                </div>
            `;
        }
    }
}

// Evita redibujar las tarjetas mientras el usuario edita controles de antena.
function isEditingAntennaControls() {
    const activeElement = document.activeElement;
    return !!activeElement && activeElement.closest(".antenna-config-panel");
}

function buildSelectOptions(values, currentValue) {
    const normalizedCurrent = Number(currentValue);
    const currentExists = values.some(value => value === normalizedCurrent);
    const allValues = currentExists || !Number.isFinite(normalizedCurrent)
        ? values
        : [normalizedCurrent, ...values].sort((left, right) => right - left);

    return allValues.map(value => `
        <option value="${value}" ${value === normalizedCurrent ? "selected" : ""}>
            ${value}
        </option>
    `).join("");
}

function getAllowedRxSensitivityValues() {
    const values = [];
    for (let value = MAX_RX_SENSITIVITY_IN_DBM; value >= MIN_RX_SENSITIVITY_IN_DBM; value -= 1) {
        values.push(value);
    }

    return values;
}

function getAllowedTxPowerValues() {
    const values = [];
    for (let value = MAX_TX_POWER_IN_DBM; value >= MIN_TX_POWER_IN_DBM; value -= TX_POWER_STEP_IN_DBM) {
        values.push(Number(value.toFixed(2)));
    }

    return values;
}

function showToastSuccess(message) {
    const container = document.getElementById("toast-container");
    if (!container || typeof bootstrap === "undefined") {
        return;
    }

    const toastElement = document.createElement("div");
    toastElement.className = "toast toast-solid-custom align-items-center";
    toastElement.setAttribute("role", "alert");
    toastElement.setAttribute("aria-live", "assertive");
    toastElement.setAttribute("aria-atomic", "true");

    toastElement.innerHTML = `
        <div class="d-flex align-items-center">
            <div class="toast-body d-flex align-items-center gap-2">
                <span class="toast-solid-icon">
                    <i class="bi bi-check-circle-fill"></i>
                </span>
                <span>${message}</span>
            </div>
            <button
                type="button"
                class="btn-close btn-close-white me-2 m-auto"
                data-bs-dismiss="toast"
                aria-label="Close">
            </button>
        </div>
    `;

    container.appendChild(toastElement);

    const toast = bootstrap.Toast.getOrCreateInstance(toastElement, {
        autohide: true,
        delay: 3500
    });

    toastElement.addEventListener("hidden.bs.toast", () => {
        toastElement.remove();
    });

    toast.show();
}

// Normaliza la respuesta del backend para asegurar que siempre existan 4 antenas por lector.
function normalizeAntennaStates(antennas) {
    const source = Array.isArray(antennas) ? antennas : [];

    return [1, 2, 3, 4].map(portNumber => {
        const current = source.find(a =>
            a.portNumber === portNumber || a.PortNumber === portNumber);

        return {
            portNumber,
            isEnabled: current?.isEnabled ?? current?.IsEnabled ?? false,
            txPowerInDbm: current?.txPowerInDbm ?? current?.TxPowerInDbm ?? DEFAULT_TX_POWER_IN_DBM,
            rxSensitivityInDbm: current?.rxSensitivityInDbm
                ?? current?.RxSensitivityInDbm
                ?? DEFAULT_RX_SENSITIVITY_IN_DBM
        };
    });
}

// Convierte la fecha de la última lectura a un texto corto y fácil de leer.
function formatLastReadText(lastTag) {
    if (!lastTag) return "Sin lecturas";

    const segundos = Math.floor((new Date() - new Date(lastTag.readTime)) / 1000);
    const minutos = Math.floor(segundos / 60);
    const horas = Math.floor(minutos / 60);
    const dias = Math.floor(horas / 24);

    if (segundos < 60) return `hace ${segundos} segundos`;
    if (minutos < 60) return `hace ${minutos} minutos`;
    if (horas < 24) return `hace ${horas} horas`;

    return `hace ${dias} dias`;
}

// Construye el bloque HTML de controles para cada antena del lector.
function buildAntennaControls(readerIp, antennas, lastTag) {
    const rxOptions = getAllowedRxSensitivityValues();
    const txOptions = getAllowedTxPowerValues();

    return antennas.map(antenna => {
        const hasRecentRead = Number(lastTag?.antenna) === antenna.portNumber;
        const stateLabel = antenna.isEnabled ? "Activa" : "Desactivada";
        const stateClass = antenna.isEnabled ? "text-success" : "text-danger";
        const dotClass = antenna.isEnabled ? "online" : "offline";
        const readBadge = hasRecentRead
            ? `<span class="badge text-bg-info ms-2">Lectura reciente</span>`
            : "";

        return `
            <li class="list-group-item antenna-config-panel">
                <div class="d-flex justify-content-between align-items-center flex-wrap gap-2 mb-2">
                    <div class="d-flex align-items-center gap-2">
                        <span class="antenna-dot ${dotClass}"></span>
                        <span class="fw-semibold">Antena ${antenna.portNumber}</span>
                        <span class="${stateClass}">${stateLabel}</span>
                        ${readBadge}
                    </div>
                    <div class="form-check form-switch m-0">
                        <input
                            class="form-check-input antenna-enabled-toggle"
                            type="checkbox"
                            data-reader-ip="${readerIp}"
                            data-port-number="${antenna.portNumber}"
                            ${antenna.isEnabled ? "checked" : ""}>
                    </div>
                </div>
                <div class="row g-2 align-items-end">
                    <div class="col-12 col-md-4">
                        <label class="form-label small mb-1">Sensibilidad</label>
                        <select
                            class="form-control form-control-sm antenna-input"
                            data-field="rx"
                            data-reader-ip="${readerIp}"
                            data-port-number="${antenna.portNumber}">
                            ${buildSelectOptions(rxOptions, antenna.rxSensitivityInDbm)}
                        </select>
                    </div>
                    <div class="col-12 col-md-4">
                        <label class="form-label small mb-1">Potencia</label>
                        <select
                            class="form-control form-control-sm antenna-input"
                            data-field="tx"
                            data-reader-ip="${readerIp}"
                            data-port-number="${antenna.portNumber}">
                            ${buildSelectOptions(txOptions, antenna.txPowerInDbm)}
                        </select>
                    </div>
                    <div class="col-12 col-md-4">
                        <button
                            type="button"
                            class="btn btn-sm btn-outline-success w-100 antenna-save-button"
                            onclick="saveAntennaConfig('${readerIp}', ${antenna.portNumber})">
                            Guardar
                        </button>
                    </div>
                </div>
                <div
                    class="small mt-2 antenna-save-message text-muted"
                    id="antenna-message-${readerIp.replaceAll('.', '-')}-${antenna.portNumber}">
                    Lista para editar
                </div>
            </li>
        `;
    }).join("");
}

// Carga los lectores y arma las tarjetas con su configuración actual de antenas.
// Carga los lectores y arma las tarjetas con su configuración actual de antenas.
async function loadStatus() {
    const container = document.getElementById("readers-container");

    try {
        const [resReaders, resTags] = await Promise.all([
            fetch("/api/readers", { headers: { "X-API-KEY": apiKey } }),
            fetch("/api/tags", { headers: { "X-API-KEY": apiKey } })
        ]);

        const readersData = await resReaders.json();
        const tagsData = await resTags.json();

        const readersMap = {};
        readersData.forEach(reader => {
            if (!reader.ip) return;
            readersMap[reader.ip] = reader;
        });

        const uniqueReaders = Object.values(readersMap);
        const tagsByReader = {};

        tagsData.forEach(tag => {
            if (!tagsByReader[tag.readerIp]) {
                tagsByReader[tag.readerIp] = [];
            }

            tagsByReader[tag.readerIp].push(tag);
        });

        container.innerHTML = "";

        if (uniqueReaders.length === 0) {
            container.innerHTML = `
                <div class="alert alert-danger text-center custom-alert" role="alert">
                    No hay lectores
                </div>
            `;
            return;
        }

        uniqueReaders.forEach((reader, index) => {
            const isConnected = !!reader.isConnected;
            const readerTags = tagsByReader[reader.ip] || [];
            const lastTag = readerTags.sort((a, b) =>
                new Date(b.readTime) - new Date(a.readTime))[0];
            const antennas = normalizeAntennaStates(reader.antennas);

            const div = document.createElement("div");
            div.className = "col-xl-3 col-lg-4 col-md-6 mb-3";
            div.innerHTML = `
                <div class="card">
                    <div class="card-body">
                        <div class="d-flex justify-content-between align-items-center gap-3 mb-3 flex-wrap">
                            <h5 class="card-title mb-0">IP del Lector ${index + 1}</h5>
                            <div class="text-end small">
                                <span class="text-muted">Ultima lectura: </span><span class="fw-semibold">${formatLastReadText(lastTag)}</span>
                            </div>
                        </div>
                        <div class="row">
                            <div class="col-9 text-center">
                                <h4>${reader.ip ?? "Sin IP"}</h4>
                            </div>
                            <div class="col-3 text-center">
                                <i class="bi bi-broadcast fs-1 ${isConnected ? "wifi-ok" : "wifi-error"}"></i>
                            </div>
                        </div>
                        <div class="text-center fw-bold mt-1 ${isConnected ? "text-success" : "text-danger"}">
                            ${reader.status ?? ""}
                        </div>
                        <hr>
                        <ul class="list-group list-group-flush">
                            ${buildAntennaControls(reader.ip, antennas, lastTag)}
                        </ul>
                    </div>
                    <div class="card-footer text-center text-disclaimer">
                        Cada lector administra sus 4 antenas de forma independiente.
                    </div>
                </div>
            `;
            container.appendChild(div);
        });
    } catch (error) {
        console.error(error);
        container.innerHTML = `
            <div class="alert alert-danger text-center custom-alert" role="alert">
                Error al cargar Lectores
            </div>
        `;
    }
}

// Envía al backend los cambios capturados en el switch y los inputs de una antena.
async function saveAntennaConfig(readerIp, portNumber) {
    const safeIp = readerIp.replaceAll(".", "-");
    const message = document.getElementById(`antenna-message-${safeIp}-${portNumber}`);
    const enabledInput = document.querySelector(
        `.antenna-enabled-toggle[data-reader-ip="${readerIp}"][data-port-number="${portNumber}"]`
    );
    const rxInput = document.querySelector(
        `.antenna-input[data-field="rx"][data-reader-ip="${readerIp}"][data-port-number="${portNumber}"]`
    );
    const txInput = document.querySelector(
        `.antenna-input[data-field="tx"][data-reader-ip="${readerIp}"][data-port-number="${portNumber}"]`
    );

    if (!enabledInput || !rxInput || !txInput || !message) {
        return;
    }

    message.textContent = "Guardando...";
    message.className = "small mt-2 antenna-save-message text-warning";

    try {
        const payload = {
            isEnabled: enabledInput.checked,
            rxSensitivityInDbm: Number.parseInt(rxInput.value, 10),
            txPowerInDbm: Number.parseFloat(txInput.value)
        };

        if (!Number.isInteger(payload.rxSensitivityInDbm)) {
            throw new Error("La sensibilidad debe ser un numero entero.");
        }

        if (payload.rxSensitivityInDbm < MIN_RX_SENSITIVITY_IN_DBM || payload.rxSensitivityInDbm > MAX_RX_SENSITIVITY_IN_DBM) {
            throw new Error(`La sensibilidad debe estar entre ${MIN_RX_SENSITIVITY_IN_DBM} y ${MAX_RX_SENSITIVITY_IN_DBM} dBm.`);
        }

        if (!Number.isFinite(payload.txPowerInDbm) || payload.txPowerInDbm < MIN_TX_POWER_IN_DBM || payload.txPowerInDbm > MAX_TX_POWER_IN_DBM) {
            throw new Error(`La potencia debe estar entre ${MIN_TX_POWER_IN_DBM} y ${MAX_TX_POWER_IN_DBM} dBm.`);
        }

        const res = await fetch(`/api/readers/${readerIp}/antennas/${portNumber}`, {
            method: "POST",
            headers: {
                "Content-Type": "application/json",
                "X-API-KEY": apiKey
            },
            body: JSON.stringify(payload)
        });

        const data = await res.json();

        if (!res.ok) {
            throw new Error(data.error || "No fue posible guardar la configuracion.");
        }

        message.textContent = data.success || "Configuracion guardada";
        message.className = "small mt-2 antenna-save-message text-success";
        showToastSuccess(`Antena ${portNumber} del lector ${readerIp} guardada correctamente.`);
        await loadStatus();
    } catch (error) {
        message.textContent = error.message || "Error al guardar";
        message.className = "small mt-2 antenna-save-message text-danger";
    }
}

// Recupera las últimas líneas del archivo de logs para mostrarlas en pantalla.
async function loadLogs() {
    const box = document.getElementById("logs-box");
    if (!box) return;

    try {
        const res = await fetch("/api/logs?lines=200", {
            headers: { "X-API-KEY": apiKey }
        });
        const text = await res.text();
        box.textContent = text || "Sin logs por el momento.";
        // Mantiene visible la línea más reciente del log.
        box.scrollTop = box.scrollHeight;
    } catch (e) {
        box.textContent = "Error al consultar /api/logs: " + e;
        // También baja al final cuando se muestra un error en el panel.
        box.scrollTop = box.scrollHeight;
    }
}

// Consulta el nivel de logging actual para mostrarlo en el panel.
async function refreshLogLevelLabel() {
    const msg = document.getElementById("log-level-output");
    const sel = document.getElementById("log-level-select");

    // Lista maestra de niveles soportados por Serilog
    const allValues = ["Verbose", "Debug", "Information", "Warning", "Error", "Fatal"];

    try {
        const res = await fetch("/api/logging/level", {
            headers: { "X-API-KEY": apiKey }
        });

        const data = await res.json();
        const normalizedCurrent = data.current_level || "Information";

        // 1. Actualizar el texto informativo del footer
        if (msg) {
            msg.textContent = "Nivel actual detectado: " + normalizedCurrent;
            msg.className = "text-info small"; // Opcional: darle un estilo de AdminKit
        }

        // 2. Reconstruir las opciones inyectando el "selected"
        if (sel) {
            sel.innerHTML = allValues.map(value => `
                <option value="${value}" ${value === normalizedCurrent ? "selected" : ""}>
                    ${value}
                </option>
            `).join("");
        }
    } catch {
        msg.textContent = "No se pudo obtener el nivel actual.";
    }
}

// Cambia el nivel de logging desde el selector del dashboard.
async function changeLogLevel() {
    const sel = document.getElementById("log-level-select");
    const msg = document.getElementById("log-level-output");
    const level = sel.value;

    try {
        const res = await fetch(`/api/logging/level/${level}`, {
            method: "POST",
            headers: { "X-API-KEY": apiKey }
        });
        const data = await res.json();
        msg.textContent = `Nivel cambiado a: ${data.new_level}`;
    } catch (e) {
        msg.textContent = "Error al cambiar nivel: " + e;
    }
}

// Carga directamente las 20 lecturas más recientes y las pinta en la tabla.
async function loadTags() {
    const tbody = document.getElementById("tagsTable");
    try {
        const res = await fetch("/api/tags?limit=20", {
            headers: { "X-API-KEY": apiKey }
        });
        const data = await res.json();

        tbody.innerHTML = "";

        data.forEach(tag => {
            const row = document.createElement("tr");
            const time = new Date(tag.readTime).toLocaleString();

            row.innerHTML = `
                <td>${tag.tag}</td>
                <td>${time}</td>
                <td>${tag.antenna}</td>
                <td>${tag.readerIp}</td>
            `;

            tbody.appendChild(row);
        });

        document.getElementById("updateTime").innerText =
            "Ultima actualizacion: " + new Date().toLocaleTimeString();
    } catch (e) {
        console.error("Error al cargar tags:", e);
    }
}

//Navbar
window.addEventListener('scroll', function () {
    const navbar = document.querySelector('.navbar');
    if (window.scrollY > 50) {
        navbar.classList.add('scrolled');
    } else {
        navbar.classList.remove('scrolled');
    }
});

// Muestra la fecha y hora local del navegador en el encabezado.
function actualizarReloj() {
    const ahora = new Date();
    const opciones = {
        weekday: "long",
        year: "numeric",
        month: "long",
        day: "numeric"
    };

    const locale = navigator.language || "es-MX";
    const fecha = ahora.toLocaleDateString(locale, opciones);
    const hora = ahora.toLocaleTimeString(locale);

    document.getElementById("fechayhora").textContent = fecha + " | " + hora;
}

document.addEventListener("DOMContentLoaded", () => {
    initApp();
});
