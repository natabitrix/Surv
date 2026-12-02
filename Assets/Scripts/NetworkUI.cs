// using Unity.Netcode;
// using UnityEngine;

// public class NetworkUI : MonoBehaviour
// {
//     void OnGUI()
//     {
//         if (!NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsServer)
//         {
//             if (GUILayout.Button("Host"))
//                 NetworkManager.Singleton.StartHost();
            
//             if (GUILayout.Button("Client"))
//                 NetworkManager.Singleton.StartClient();
//         }
//         else
//         {
//             GUILayout.Label(NetworkManager.Singleton.IsHost ? "Host" : "Client");
//             if (GUILayout.Button("Shutdown"))
//                 NetworkManager.Singleton.Shutdown();
//         }
//     }
// }