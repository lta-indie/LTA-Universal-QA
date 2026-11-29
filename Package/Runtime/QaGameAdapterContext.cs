namespace LTA.UniversalQA
{
    public static class QaGameAdapterContext
    {
        // The editor workflow supplies the saved scene path during its PlayMode run.
        public static string ScenePath
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.SessionState.GetString("LTA.UniversalQA.GameAdapterScenePath", "");
#else
                return "";
#endif
            }
        }
    }
}
