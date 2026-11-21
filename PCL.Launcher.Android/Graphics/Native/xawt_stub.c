/*
 * Minimal AWT/X11 native shim for Android.
 *
 * Android has no X11.  This library only satisfies the JVM's JNI lookups when
 * java.awt classes initialize; it does not create windows or a display.
 *
 * The symbol list is the ABI required by OpenJDK's java.desktop module.  The
 * implementations are intentionally empty and are original code for WMCL.
 */
#include <jni.h>

#define WMCL_JNI_EXPORT(name, params) \
    JNIEXPORT void JNICALL name params {}

WMCL_JNI_EXPORT(Java_java_awt_AWTEvent_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Button_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Checkbox_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Component_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Container_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Cursor_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Dialog_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Event_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_FileDialog_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Frame_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Insets_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_KeyboardFocusManager_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Menu_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_MenuComponent_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_MenuItem_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_ScrollPane_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Scrollbar_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_TextArea_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_TextField_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_TrayIcon_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_Window_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_event_InputEvent_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_java_awt_event_KeyEvent_initIDs, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_sun_awt_SunToolkit_closeSplashScreen, (JNIEnv *env, jclass cls))
WMCL_JNI_EXPORT(Java_sun_awt_UNIXToolkit_nativeSync, (JNIEnv *env, jobject self))

JNIEXPORT void JNICALL
Java_java_awt_AWTEvent_nativeSetSource(JNIEnv *env, jobject self, jobject source)
{
    (void)env;
    (void)self;
    (void)source;
}

JNIEXPORT void JNICALL
Java_java_awt_Cursor_finalizeImpl(JNIEnv *env, jclass cls, jlong nativeCursor)
{
    (void)env;
    (void)cls;
    (void)nativeCursor;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_check_1gtk(JNIEnv *env, jclass cls, jint version)
{
    (void)env;
    (void)cls;
    (void)version;
    return JNI_FALSE;
}

JNIEXPORT jint JNICALL
Java_sun_awt_UNIXToolkit_get_1gtk_1version(JNIEnv *env, jclass cls)
{
    (void)env;
    (void)cls;
    return 1;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_gtkCheckVersionImpl(JNIEnv *env, jobject self,
                                             jint major, jint minor, jint micro)
{
    (void)env;
    (void)self;
    (void)major;
    (void)minor;
    (void)micro;
    return JNI_FALSE;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_load_1gtk(JNIEnv *env, jclass cls, jint version,
                                   jboolean verbose)
{
    (void)env;
    (void)cls;
    (void)version;
    (void)verbose;
    return JNI_FALSE;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_load_1gtk_1icon(JNIEnv *env, jobject self, jstring filename)
{
    (void)env;
    (void)self;
    (void)filename;
    return JNI_FALSE;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_load_1stock_1icon(JNIEnv *env, jobject self,
                                           jint widgetType, jstring stockId,
                                           jint iconSize, jint textDirection,
                                           jstring detail)
{
    (void)env;
    (void)self;
    (void)widgetType;
    (void)stockId;
    (void)iconSize;
    (void)textDirection;
    (void)detail;
    return JNI_FALSE;
}

JNIEXPORT jboolean JNICALL
Java_sun_awt_UNIXToolkit_unload_1gtk(JNIEnv *env, jclass cls)
{
    (void)env;
    (void)cls;
    return JNI_FALSE;
}
