using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.CloudCode;
using Unity.Services.CloudSave;
using Unity.Services.CloudSave.Models.Data.Player;
using UnityEngine;
using UnityEngine.UI;

namespace Cloud2026.Services
{
    public sealed class ReproductorCombate : MonoBehaviour
    {
        private GameObject ventana;
        private TMP_FontAsset fuente;
        private TMP_Text salida;
        private TMP_Text estadoEquipo, estadoProgresion;
        private (string Jugador, string Rival, string[] Equipo, string Id)? operacionPendiente;
        private UGSEconomiaService economia;
        private Resultado previo;
        private string jugadorPrevio;
        private readonly List<string> equipo = new();
        private Transform opciones, candidatos;
        private TMP_InputField nombreDefensa, nivelDefensa;
        private bool ocupado;
        private GameObject ventanaLiveOps;
        private TMP_Text textoEvento, textoRanking, textoBonus;
        private string nombreEvento;
        private double finEventoLocal;
        private Coroutine actualizarEvento;
        private string primerCombateJugador;

        public event Action<Accion> AccionReproducida;
        public event Action<bool> CombateTerminado;

        public void Configurar(TMP_Text origen, UGSEconomiaService servicio)
        {
            fuente = origen.font;
            economia = servicio;
            Boton(origen.transform.parent, "Combate de práctica", Abrir).transform.SetSiblingIndex(1);
            var canvas = origen.GetComponentInParent<Canvas>(true);
            ventana = new GameObject("Combate de práctica", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)ventana.transform;
            rect.SetParent(canvas.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            ventana.GetComponent<Image>().color = new Color32(16, 24, 39, 255);

            var contenido = new GameObject("Panel", typeof(RectTransform), typeof(VerticalLayoutGroup));
            var panel = (RectTransform)contenido.transform;
            panel.SetParent(rect, false);
            panel.anchorMin = new Vector2(.12f, .06f);
            panel.anchorMax = new Vector2(.88f, .94f);
            panel.offsetMin = panel.offsetMax = Vector2.zero;
            var layout = contenido.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 7;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = true;

            Texto(panel, "Combate de práctica", 34);
            estadoEquipo = Texto(panel, "Equipo", 23);
            opciones = Fila(panel);
            var rivales = Fila(panel);
            Boton(rivales, "Bandidos", () => _ = PelearAsync("bandidos"));
            Boton(rivales, "Cazadores", () => _ = PelearAsync("cazadores"));
            Boton(rivales, "Guardia real", () => _ = PelearAsync("guardia_real"));
            var defensa = Fila(panel);
            nombreDefensa = Campo(defensa, "Nombre público", "Mi defensa");
            nivelDefensa = Campo(defensa, "Nivel", "20");
            Boton(defensa, "Publicar defensa", () => _ = PublicarAsync());
            Boton(defensa, "Buscar rival", () => _ = BuscarAsync());
            candidatos = Fila(panel);
            salida = Texto(panel, "Elige hasta tres héroes y un rival.", 23);
            estadoProgresion = Texto(panel, "", 18);
            var talentos = Fila(panel);
            Boton(talentos, "Ataque I", () => _ = DesbloquearAsync("TALENTO_ATAQUE_1"));
            Boton(talentos, "Ataque II", () => _ = DesbloquearAsync("TALENTO_ATAQUE_2"));
            Boton(talentos, "Defensa I", () => _ = DesbloquearAsync("TALENTO_DEFENSA_1"));
            Boton(talentos, "Maestría", () => _ = DesbloquearAsync("MAESTRIA"));
            var controles = Fila(panel);
            Boton(controles, "Repetir último", () => _ = EjecutarAsync(null));
            Boton(controles, "Volver", () => { if (!ocupado) ventana.SetActive(false); });
            ventanaLiveOps = Instantiate(ventana, canvas.transform);
            ventanaLiveOps.name = "Temporada y evento";
            var panelLiveOps = ventanaLiveOps.transform.GetChild(0);
            foreach (Transform hijo in panelLiveOps)
            {
                hijo.gameObject.SetActive(false);
                Destroy(hijo.gameObject);
            }
            Texto(panelLiveOps, "Temporada y evento", 28);
            textoEvento = Texto(panelLiveOps, "", 18);
            var accionesLiveOps = Fila(panelLiveOps);
            Boton(accionesLiveOps, "Actualizar ranking", () => _ = ConsultarRankingAsync());
            Boton(accionesLiveOps, "Bonus de bienvenida", () => _ = ReclamarBienvenidaAsync());
            Boton(accionesLiveOps, "Volver", () =>
            {
                if (actualizarEvento != null) StopCoroutine(actualizarEvento);
                actualizarEvento = null;
                ventanaLiveOps.SetActive(false);
            });
            textoBonus = Texto(panelLiveOps, "", 18);
            textoRanking = Texto(panelLiveOps, "", 16);
            var guia = Texto(panelLiveOps, "Para practicar, elige hasta tres héroes, selecciona un rival y observa el registro de turnos.", 17);
            var estadoConsentimiento = Texto(panelLiveOps, "Analítica opcional de uso de juego.", 17);
            var consentimiento = Fila(panelLiveOps);
            Boton(consentimiento, "Aceptar analítica", () =>
            {
                Telemetria.CambiarConsentimiento(true);
                estadoConsentimiento.text = "Analítica habilitada.";
            });
            Boton(consentimiento, "Desactivar analítica", () =>
            {
                Telemetria.CambiarConsentimiento(false);
                estadoConsentimiento.text = "Analítica desactivada.";
            });
            Boton(consentimiento, "Guía completada", () =>
            {
                Telemetria.Registrar("tutorial_completado");
                guia.text = "Guía completada.";
            });
            Boton(origen.transform.parent, "Temporada y evento", () =>
            {
                ventanaLiveOps.SetActive(true);
                estadoConsentimiento.text = Telemetria.Permitida ? "Analítica habilitada." : "Analítica opcional de uso de juego.";
                if (actualizarEvento == null) actualizarEvento = StartCoroutine(ActualizarEvento());
                _ = ConsultarRankingAsync();
            }).transform.SetSiblingIndex(2);
            ventanaLiveOps.SetActive(false);
            ventana.SetActive(false);
        }

        private IEnumerator ActualizarEvento()
        {
            while (ventanaLiveOps.activeSelf)
            {
                if (AuthenticationService.Instance.IsSignedIn)
                {
                    var jugador = AuthenticationService.Instance.PlayerId;
                    var consulta = LiveOpsCliente.ConsultarEvento();
                    yield return new WaitUntil(() => consulta.IsCompleted);
                    if (AuthenticationService.Instance.PlayerId == jugador && consulta.Status == TaskStatus.RanToCompletion)
                    {
                        var evento = consulta.Result;
                        finEventoLocal = evento.activo ? Time.realtimeSinceStartupAsDouble + evento.segundosRestantes : 0;
                        nombreEvento = evento.activo
                            ? $"{evento.campana.nombre} · descuento {evento.campana.descuentoTienda:P0} · daño ×{evento.campana.multiplicadorDano:0.##}"
                            : "No hay una campaña activa.";
                    }
                    else
                    {
                        _ = consulta.Exception;
                        finEventoLocal = 0;
                        nombreEvento = "Campaña no disponible.";
                    }
                }
                else
                {
                    finEventoLocal = 0;
                    nombreEvento = "Inicia sesión para consultar la campaña.";
                }
                for (int segundo = 0; segundo < 15 && ventanaLiveOps.activeSelf; segundo++)
                {
                    var restantes = Math.Max(0, finEventoLocal - Time.realtimeSinceStartupAsDouble);
                    textoEvento.text = restantes > 0 ? $"{nombreEvento} · {TimeSpan.FromSeconds(restantes):d\\.hh\\:mm\\:ss}" :
                        finEventoLocal > 0 ? "Campaña finalizada." : nombreEvento;
                    yield return new WaitForSecondsRealtime(1);
                }
            }
            actualizarEvento = null;
        }

        private async Task ConsultarRankingAsync()
        {
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                textoRanking.text = "Inicia sesión para consultar la temporada.";
                return;
            }
            var jugador = AuthenticationService.Instance.PlayerId;
            textoRanking.text = "Cargando temporada…";
            try
            {
                var ranking = await LiveOpsCliente.ConsultarTemporada();
                if (AuthenticationService.Instance.PlayerId == jugador) textoRanking.text = ranking.Formato();
            }
            catch (Exception) { textoRanking.text = "Clasificación no disponible."; }
        }

        private async Task ReclamarBienvenidaAsync()
        {
            if (!AuthenticationService.Instance.IsSignedIn) return;
            var jugador = AuthenticationService.Instance.PlayerId;
            try
            {
                var resultado = await LiveOpsCliente.ReclamarBonus();
                if (AuthenticationService.Instance.PlayerId != jugador) return;
                textoBonus.text = resultado.mensaje;
                if (resultado.exito) await economia.CargarEconomia();
            }
            catch (Exception) { textoBonus.text = "No se pudo confirmar el bonus."; }
        }

        private async void Abrir()
        {
            ventana.SetActive(true);
            if (ocupado)
                return;

            equipo.Clear();
            estadoEquipo.text = "Equipo vacío";
            foreach (Transform opcion in opciones)
            {
                opcion.gameObject.SetActive(false);
                Destroy(opcion.gameObject);
            }
            ocupado = true;
            estadoProgresion.text = "";
            salida.text = "Cargando inventario…";
            try
            {
                var datos = await CloudSaveService.Instance.Data.Player.LoadAsync(new HashSet<string> { "inventario" },
                    new LoadOptions(new ProtectedReadAccessClassOptions()));
                var heroes = datos.TryGetValue("inventario", out var item)
                    ? item.Value.GetAs<InventarioJugador>().heroes : new List<string>();
                foreach (var heroe in heroes.Distinct())
                {
                    Boton(opciones, Nombre(heroe), () =>
                    {
                        if (ocupado) return;
                        if (!equipo.Remove(heroe) && equipo.Count < 3) equipo.Add(heroe);
                        estadoEquipo.text = equipo.Count == 0 ? "Equipo vacío" : string.Join(" · ", equipo.Select(Nombre));
                    });
                }
                estadoProgresion.text = await ProgresionCliente.RefrescarAsync();
                salida.text = heroes.Count > 0 ? "Elige hasta tres héroes y un rival." : "Compra un héroe antes de combatir.";
            }
            catch (Exception ex)
            {
                salida.text = $"No se pudo leer el inventario protegido. {ex.Message}";
            }
            finally { ocupado = false; }
        }

        private async Task PublicarAsync()
        {
            if (ocupado) return;
            if (string.IsNullOrWhiteSpace(nombreDefensa.text) || !int.TryParse(nivelDefensa.text, out int nivel)
                || nivel < 1 || nivel > 100)
            {
                salida.text = "Escribe un nombre público y un nivel entre 1 y 100.";
                return;
            }
            ocupado = true;
            try
            {
                await RivalesCliente.PublicarDefensaAsync(nombreDefensa.text.Trim(), equipo, nivel);
                salida.text = "Defensa pública guardada.";
            }
            catch (Exception ex) { salida.text = $"No se pudo publicar. {ex.Message}"; }
            finally { ocupado = false; }
        }

        private async Task BuscarAsync()
        {
            if (ocupado) return;
            ocupado = true;
            foreach (Transform hijo in candidatos)
            {
                hijo.gameObject.SetActive(false);
                Destroy(hijo.gameObject);
            }
            try
            {
                var r = await RivalesCliente.BuscarAsync();
                salida.text = $"{r.mensaje} Consultas: {r.consultas} · Lecturas: {r.lecturasConsumidas}";
                if (!r.hubo)
                {
                    salida.text += "\nPuedes elegir un rival de práctica.";
                    return;
                }
                foreach (var rival in r.candidatos.Take(3))
                    Boton(candidatos, $"{rival.nombre} · Nv {rival.nivel}", () => _ = PelearAsync(rival.playerId));
                Debug.Log($"[Lab 9] Nv {r.nivel} | {r.minimo}–{r.maximo} | {r.candidatos.Count} rivales | {r.consultas} consultas | {r.lecturasConsumidas} lecturas");
            }
            catch (Exception ex) { salida.text = $"No se pudo buscar. {ex.Message}"; }
            finally { ocupado = false; }
        }

        private TMP_InputField Campo(Transform parent, string titulo, string valor)
        {
            var nodo = new GameObject(titulo, typeof(RectTransform), typeof(Image), typeof(TMP_InputField), typeof(LayoutElement));
            nodo.transform.SetParent(parent, false);
            nodo.GetComponent<Image>().color = new Color32(33, 48, 66, 255);
            var layout = nodo.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 39;
            var input = nodo.GetComponent<TMP_InputField>();
            var texto = Texto(nodo.transform, "", 18);
            texto.rectTransform.anchorMin = Vector2.zero;
            texto.rectTransform.anchorMax = Vector2.one;
            texto.rectTransform.offsetMin = new Vector2(5, 2);
            texto.rectTransform.offsetMax = new Vector2(-5, -2);
            input.textViewport = texto.rectTransform;
            input.textComponent = texto;
            input.characterLimit = titulo == "Nivel" ? 3 : 36;
            input.text = valor;
            return input;
        }

        public static string NuevaOperacion() => Guid.NewGuid().ToString("D");

        private async Task DesbloquearAsync(string idNodo)
        {
            if (ocupado) return;
            ocupado = true;
            try
            {
                var respuesta = await ProgresionCliente.DesbloquearAsync(idNodo);
                salida.text = respuesta.mensaje;
                if (respuesta.exito)
                {
                    estadoProgresion.text = await ProgresionCliente.RefrescarAsync();
                    await economia.CargarEconomia();
                }
            }
            catch (Exception ex) { salida.text = $"No se pudo consultar el nodo. {ex.Message}"; }
            finally { ocupado = false; }
        }

        public Task PelearAsync(string idRival) => EjecutarAsync(idRival);

        private async Task EjecutarAsync(string idRival)
        {
            if (ocupado) return;
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                salida.text = "Inicia sesión para combatir.";
                return;
            }

            ocupado = true;
            bool reproduciendo = false;
            var jugador = AuthenticationService.Instance.PlayerId;
            salida.text = "Consultando Cloud Code…";
            try
            {
                Dictionary<string, object> argumentos = null;
                if (idRival != null)
                {
                    if (!operacionPendiente.HasValue || operacionPendiente.Value.Jugador != jugador)
                        operacionPendiente = (jugador, idRival, equipo.ToArray(), NuevaOperacion());
                    var operacion = operacionPendiente.Value;
                    if (operacion.Rival != idRival)
                    {
                        salida.text = "Primero vuelve a elegir el rival del combate pendiente.";
                        return;
                    }
                    if (!string.Equals(primerCombateJugador, jugador, StringComparison.Ordinal))
                    {
                        primerCombateJugador = jugador;
                        Telemetria.Registrar("primer_combate_iniciado");
                    }
                    Telemetria.Registrar("combate_iniciado");
                    argumentos = new Dictionary<string, object>
                    {
                        ["equipo"] = operacion.Equipo, ["idRival"] = operacion.Rival, ["idOperacion"] = operacion.Id
                    };
                }
                var resultado = await CloudCodeService.Instance.CallModuleEndpointAsync<Resultado>(
                    "Tienda", idRival == null ? "RepetirCombate" : "ResolverCombate", argumentos);
                if (AuthenticationService.Instance.PlayerId != jugador)
                    return;
                if (idRival != null && !resultado.reintentar)
                    operacionPendiente = null;
                if (!resultado.exito)
                {
                    salida.text = resultado.mensaje;
                    Debug.Log($"[Lab 8] {resultado.mensaje}");
                    return;
                }

                if (!resultado.repeticion && !resultado.repetida)
                    Telemetria.Registrar(resultado.victoria ? "combate_ganado" : "combate_perdido",
                        ("nivel", resultado.nivelCuenta));
                var determinismo = resultado.repeticion && previo != null && jugadorPrevio == jugador
                    ? (MismoBattleLog(previo, resultado) ? " | battle log idéntico" : " | battle log distinto") : "";
                if (!resultado.repeticion && economia != null)
                {
                    previo = resultado;
                    jugadorPrevio = jugador;
                    try
                    {
                        await economia.CargarEconomia();
                        estadoProgresion.text = await ProgresionCliente.RefrescarAsync();
                    }
                    catch (Exception ex)
                    {
                        estadoProgresion.text = "La progresión se guardó. Vuelve a abrir el panel para refrescarla.";
                        Debug.LogWarning(ex.Message);
                    }
                }
                Debug.Log($"[Lab 8] {resultado.mensaje} | {resultado.idRival} | semilla {resultado.semilla} | {resultado.battleLog.Count} acciones{determinismo}");
                StartCoroutine(Reproducir(resultado, determinismo));
                reproduciendo = true;
                return;
            }
            catch (Exception ex)
            {
                salida.text = idRival == null ? $"No se pudo obtener la repetición. {ex.Message}" :
                    "Sin confirmación. Elige el mismo rival para reintentar con la operación guardada.";
            }
            finally
            {
                if (!reproduciendo) ocupado = false;
            }
        }

        private IEnumerator Reproducir(Resultado r, string determinismo)
        {
            int[] propio = r.equipoPropio.Select(u => u.vida).ToArray();
            int[] rival = r.equipoRival.Select(u => u.vida).ToArray();
            salida.text = Barras(r, propio, rival);
            yield return new WaitForSecondsRealtime(.6f);
            foreach (var accion in r.battleLog)
            {
                (accion.atacantePropio ? rival : propio)[accion.indiceObjetivo] = accion.vidaRestante;
                salida.text = Barras(r, propio, rival) +
                    $"\nTurno {accion.turno} · {Nombre(accion.atacante)} → {Nombre(accion.objetivo)} · {accion.dano} de daño";
                AccionReproducida?.Invoke(accion);
                yield return new WaitForSecondsRealtime(.6f);
            }
            salida.text = Barras(r, propio, rival) + $"\n{r.mensaje} · Semilla {r.semilla}" +
                (r.repeticion ? $"\nRepetición{determinismo}" : $"\nPremio: {r.premio} ORO · {r.experiencia} XP · Saldo: {r.saldo} ORO" +
                    (r.botin == null ? "" : $" · Botín: {r.botin.id} ×{r.botin.cantidad}"));
            ocupado = false;
            CombateTerminado?.Invoke(r.victoria);
        }

        public static bool MismoBattleLog(Resultado a, Resultado b)
        {
            if (a.semilla != b.semilla || a.victoria != b.victoria || a.battleLog.Count != b.battleLog.Count)
                return false;
            return a.battleLog.Zip(b.battleLog, (x, y) => x.turno == y.turno && x.atacante == y.atacante &&
                x.objetivo == y.objetivo && x.atacantePropio == y.atacantePropio && x.indiceAtacante == y.indiceAtacante &&
                x.indiceObjetivo == y.indiceObjetivo && x.dano == y.dano && x.vidaRestante == y.vidaRestante).All(igual => igual);
        }

        private static string Barras(Resultado r, int[] propio, int[] rival) =>
            "Tu equipo\n" + Equipo(r.equipoPropio, propio) + "\nRival\n" + Equipo(r.equipoRival, rival);

        private static string Equipo(List<Unidad> unidades, int[] vidas) =>
            string.Join("\n", unidades.Select((u, i) =>
            {
                int llenos = Mathf.CeilToInt(10f * vidas[i] / u.vida);
                return $"{Nombre(u.id)}  {new string('#', llenos)}{new string('-', 10 - llenos)}  {vidas[i]}/{u.vida}";
            }));

        private static string Nombre(string id) => id.Replace("HEROE_", "").Replace('_', ' ');

        private static Transform Fila(Transform parent)
        {
            var fila = new GameObject("Opciones", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            fila.transform.SetParent(parent, false);
            var layout = fila.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            layout.childForceExpandHeight = false;
            return fila.transform;
        }

        private TMP_Text Texto(Transform parent, string texto, int tamano)
        {
            var nodo = new GameObject("Texto", typeof(RectTransform), typeof(TextMeshProUGUI));
            nodo.transform.SetParent(parent, false);
            var tmp = nodo.GetComponent<TextMeshProUGUI>();
            tmp.font = fuente;
            tmp.fontSize = tamano;
            tmp.text = texto;
            tmp.raycastTarget = false;
            return tmp;
        }

        private GameObject Boton(Transform parent, string titulo, Action pulsar)
        {
            var nodo = new GameObject(titulo, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            nodo.transform.SetParent(parent, false);
            var layout = nodo.GetComponent<LayoutElement>();
            layout.minHeight = layout.preferredHeight = 39;
            nodo.GetComponent<Image>().color = new Color32(43, 75, 112, 255);
            nodo.GetComponent<Button>().onClick.AddListener(() => pulsar());
            var texto = Texto(nodo.transform, titulo, 19);
            texto.richText = false;
            texto.alignment = TextAlignmentOptions.Center;
            texto.rectTransform.anchorMin = Vector2.zero;
            texto.rectTransform.anchorMax = Vector2.one;
            texto.rectTransform.offsetMin = texto.rectTransform.offsetMax = Vector2.zero;
            return nodo;
        }

        [Serializable] public sealed class Unidad
        {
            public string id;
            public int vida, ataque, defensa, velocidad;
        }

        [Serializable] public sealed class Accion
        {
            public int turno, indiceAtacante, indiceObjetivo, dano, vidaRestante;
            public string atacante, objetivo;
            public bool atacantePropio;
        }

        [Serializable] public sealed class Resultado
        {
            public bool exito, victoria, repeticion, repetida, reintentar;
            public string mensaje, idRival, fechaUtc, idOperacion;
            public int semilla, premio, saldo, experiencia, nivelCuenta, puestoEnRanking;
            public List<ProgresionCliente.NivelHeroe> heroesQueSubieron;
            public ProgresionCliente.Botin botin;
            public List<Unidad> equipoPropio, equipoRival;
            public List<Accion> battleLog;
        }
    }
}
