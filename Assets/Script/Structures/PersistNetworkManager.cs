using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

/// <summary>
/// Marks NetworkManager's GameObject as persistent across scene loads, so
/// an active session survives the transition from the main menu into the
/// game scene.
///
/// Every time the main menu loads (including twice when pressing Play in
/// the editor, see DefaultSceneLoader), the scene brings its own
/// NetWorkManager object. The first one is kept alive across scenes. For
/// later copies only the networking parts are removed: the same object also
/// holds NetworkUI, which the menu's Host and Join buttons call, so the
/// object itself must stay in the menu.
/// </summary>
public class PersistNetworkManager : MonoBehaviour
{
    bool duplicate;

    void Awake()
    {
        NetworkManager mine = GetComponent<NetworkManager>();
        NetworkManager existing = NetworkManager.Singleton;

        if (existing != null && existing != mine)
        {
            duplicate = true;

            // Remove this copy's networking (the kept NetworkManager handles
            // everything). NetworkUI stays: it always uses NetworkManager.Singleton.
            ClientDisconnectHandler handler = GetComponent<ClientDisconnectHandler>();
            if (handler != null) Destroy(handler);
            UnityTransport transport = GetComponent<UnityTransport>();
            if (transport != null) Destroy(transport);
            if (mine != null) Destroy(mine);
            return;
        }

        DontDestroyOnLoad(gameObject);
        ConnectionGate.Install(mine);
    }

    void Start()
    {
        // NetworkManager marks its object as kept-across-scenes on enable.
        // Put this leftover copy back in the menu scene, so it's unloaded
        // with the menu instead of piling up.
        if (duplicate && transform.parent == null)
        {
            Scene active = SceneManager.GetActiveScene();
            if (gameObject.scene != active && active.IsValid() && active.isLoaded)
                SceneManager.MoveGameObjectToScene(gameObject, active);
        }
    }
}
