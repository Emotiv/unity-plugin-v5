package com.emotiv.unityplugin;

import android.app.Application;
import com.emotiv.CortexLibInterface;
import com.emotiv.CortexLogHandler;
import com.emotiv.CortexLogLevel;
import com.emotiv.EmotivLibraryLoader;
import com.emotiv.CortexLib;
import android.util.Log;

public class CortexLibManager {
    private CortexLibManager() {}

    // This method should be called before start(), stop()
    public static void load(Application application, android.app.Activity activity) {
       Log.i("CortexLibManager", "load start: ");
        EmotivLibraryLoader loader = new EmotivLibraryLoader(application);
        loader.load(activity);
    }

    // CortexLib requires some permissions and
    // this method should be called after users granted permissions to the app
    public static boolean start(CortexLibInterface cortexLibInterface) {
        // start the CortexLib
        return CortexLib.start(cortexLibInterface);
    }

    // This method should be called before the app is about to quit
    public static void stop() {
        CortexLib.stop();
    }
}
