package com.emotiv.unityplugin;

import android.app.Application;
import com.emotiv.CortexLibInterface;
import com.emotiv.CortexLogHandler;
import com.emotiv.CortexLogLevel;
import com.emotiv.EmotivLibraryLoader;
import com.emotiv.CortexLib;
import android.util.Log;

public class CortexLibManager {
    public static void load(Application application, android.app.Activity activity) {
       Log.i("CortexLibManager", "load start: ");
        EmotivLibraryLoader loader = new EmotivLibraryLoader(application);
        loader.load(activity);
    }
}
