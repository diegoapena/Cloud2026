using System;
using UnityEngine;
using Cloud2026.Services;

namespace Cloud2026.Core
{
    /// <summary>
    /// Punto de entrada del juego. Gestiona el ciclo de vida de los servicios UGS
    /// y la persistencia de la sesión entre escenas.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        [Header("Servicios")]
        [SerializeField] private UGSAuthService authService;

        [Tooltip("Wrapper de Cloud Code. Necesita sesión iniciada para poder llamar al servidor.")]
        [SerializeField] private UGSCloudCodeService cloudCodeService;

        [Tooltip("Cliente del módulo TurnMatch: partidas por turnos con idempotencia.")]
        [SerializeField] private UGSTurnMatchService turnMatchService;

        [Tooltip("Wrapper de Cloud Save: guarda y carga el perfil del jugador. Necesita sesión iniciada.")]
        [SerializeField] private UGSCloudSaveService cloudSaveService;

        [Header("Configuración de Arranque")]
        [Tooltip("Si es true, no destruye este GameObject al cargar nuevas escenas.")]
        [SerializeField] private bool persistAcrossScenes = true;

        [Tooltip("Si es true, intenta realizar login anónimo automático tras inicializar.")]
        [SerializeField] private bool autoLoginAnonymous = false;

        [SerializeField] private UGSRemoteConfigService remoteConfigService;
        [SerializeField] private UGSEconomiaService economiaService;
        public IAuthService AuthService => authService;

        public ICloudCodeService CloudCodeService => cloudCodeService;

        public ITurnMatchService TurnMatchService => turnMatchService;

        public ICloudSaveService CloudSaveService => cloudSaveService;

        public event Action OnServicesReady;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;

            if (persistAcrossScenes)
            {
                DontDestroyOnLoad(gameObject);
            }

            EnsureServicesAssigned();
        }

        private async void Start()
        {
            if (authService == null)
                return;

            await authService.InitializeAsync();
            authService.OnSignedIn += CargarServiciosDeJugador;
            authService.OnSignedOut += economiaService.LimpiarEstado;
            OnServicesReady?.Invoke();

            if (authService.IsSignedIn)
                CargarServiciosDeJugador(authService.PlayerId);
            else if (autoLoginAnonymous)
                await authService.SignInAnonymouslyAsync();
        }

        private async void CargarServiciosDeJugador(string playerId)
        {
            if (remoteConfigService != null)
                await remoteConfigService.InicializarYDescargar();
            if (this != null && authService.IsSignedIn && authService.PlayerId == playerId)
                await economiaService.CargarEconomia();
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;

            if (authService != null)
            {
                authService.OnSignedIn -= CargarServiciosDeJugador;
                if (economiaService != null)
                    authService.OnSignedOut -= economiaService.LimpiarEstado;
            }
            Instance = null;
        }

        private void EnsureServicesAssigned()
        {
            authService = EnsureComponent(authService);
            cloudCodeService = EnsureComponent(cloudCodeService);
            turnMatchService = EnsureComponent(turnMatchService);
            cloudSaveService = EnsureComponent(cloudSaveService);
            remoteConfigService = EnsureComponent(remoteConfigService);
            economiaService = EnsureComponent(economiaService);

        }

        /// <summary>
        /// Devuelve el servicio ya asignado en el inspector; si falta, lo busca entre
        /// los hijos y, como último recurso, lo añade a este mismo GameObject.
        /// </summary>
        private T EnsureComponent<T>(T current) where T : Component
        {
            if (current != null)
            {
                return current;
            }


            var found = GetComponentInChildren<T>();
            return found != null ? found : gameObject.AddComponent<T>();
        }
    }
}
