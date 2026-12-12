package io.myphone.desk;

import android.app.Activity;
import android.content.Intent;
import android.graphics.*;
import android.hardware.*;
import android.os.*;
import android.view.*;
import org.json.*;
import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.*;

public final class Desk extends Activity {
    private Board board;
    private Link link;
    private SensorManager sensors;
    private HandlerThread sampling;
    private final Handler ui=new Handler(Looper.getMainLooper());

    @Override public void onCreate(Bundle saved) {
        super.onCreate(saved);
        sensors=(SensorManager)getSystemService(SENSOR_SERVICE);
        sampling=new HandlerThread("MyPhone IMU");
        sampling.start();
        board=new Board();
        setContentView(board);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        View decor=getWindow().getDecorView();
        decor.setSystemUiVisibility(5894);
        if(Build.VERSION.SDK_INT>=30) {
            getWindow().setDecorFitsSystemWindows(false);
            WindowInsetsController controller=decor.getWindowInsetsController();
            if(controller!=null){
                controller.hide(WindowInsets.Type.systemBars());
                controller.setSystemBarsBehavior(WindowInsetsController.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE);
            }
        }
    }
    @Override protected void onNewIntent(Intent intent){super.onNewIntent(intent);setIntent(intent);connect();}
    @Override protected void onStart(){super.onStart();connect();}
    @Override protected void onStop(){disconnect();super.onStop();}
    @Override protected void onDestroy(){sampling.quitSafely();super.onDestroy();}
    private void disconnect(){
        if(link!=null){link.close();link=null;}
    }
    private void connect(){
        disconnect();
        Intent i=getIntent();
        int port=i.getIntExtra("port",0);
        String token=i.getStringExtra("key");
        board.reset();
        if(port<1||port>65535||token==null)return;
        board.status="正在连接电脑…";
        link=new Link(port,token);
        new Thread(link,"MyPhone USB").start();
    }
    private final class Link implements Runnable,SensorEventListener {
        final Socket socket=new Socket();
        final int port;
        final String key;
        final BlockingQueue<String> queue=new ArrayBlockingQueue<>(1024);
        volatile boolean closed;
        Thread writer;
        long gt,rt,at;
        final float[] gyro=new float[3],q={1,0,0,0};
        Link(int p,String k){port=p;key=k;}
        void send(String s){
            if(!closed&&!queue.offer(s))close();
        }
        void close(){
            closed=true;
            sensors.unregisterListener(this);
            if(writer!=null)writer.interrupt();
            try{socket.close();}catch(IOException ignored){}
        }
        public void run(){
            try{
                socket.connect(new InetSocketAddress("127.0.0.1",port),4000);
                socket.setSoTimeout(15000);
                socket.setTcpNoDelay(true);
                DataInputStream in=new DataInputStream(new BufferedInputStream(socket.getInputStream(),65536));
                BufferedWriter out=new BufferedWriter(new OutputStreamWriter(socket.getOutputStream(),StandardCharsets.UTF_8));
                out.write("MY2 "+key+"\n");out.flush();
                writer=new Thread(()->{
                    try{
                        while(!closed){out.write(queue.take());out.newLine();out.flush();}
                    }catch(IOException e){close();}catch(InterruptedException done){Thread.currentThread().interrupt();}
                },"MyPhone uplink");
                writer.start();
                while(!closed){
                    int n=in.readInt();
                    if(n<=0 || n>12000000)throw new IOException("帧长度错误");
                    byte[] data=new byte[n];
                    in.readFully(data);
                    if(data[0]=='{'){
                        JSONObject state=new JSONObject(new String(data,StandardCharsets.UTF_8));
                        ui.post(()->{
                            if(link!=this || closed)return;
                            String mode=state.optString("mode");
                            if("exit".equals(mode)){finish();return;}
                            if("imu".equals(mode) && !mode.equals(board.mode))startImu(state.optInt("hz",100));
                            if(state.optBoolean("buzz"))((Vibrator)getSystemService(VIBRATOR_SERVICE)).vibrate(
                                VibrationEffect.createOneShot(180,VibrationEffect.DEFAULT_AMPLITUDE));
                            board.mode=mode;board.state=state;board.invalidate();
                        });
                    }else{
                        Bitmap image=BitmapFactory.decodeByteArray(data,0,n);
                        if(image==null)throw new IOException("无法解码副屏画面");
                        ui.post(()->{
                            if(link==this&&!closed){board.mode="display";board.frame=image;board.invalidate();send("F");}
                        });
                    }
                }
            }catch(IOException|JSONException e){
                ui.post(()->{if(link==this){board.reset();board.status="连接已断开，请从电脑重新启动";board.invalidate();}});
            }finally{close();}
        }
        void startImu(int rate){
            Handler handler=new Handler(sampling.getLooper());
            for(int type:new int[]{Sensor.TYPE_GYROSCOPE,Sensor.TYPE_ROTATION_VECTOR,Sensor.TYPE_ACCELEROMETER}){
                Sensor sensor=sensors.getDefaultSensor(type);
                if(sensor==null||!sensors.registerListener(this,sensor,1000000/Math.min(200,Math.max(10,rate)),0,handler))
                    send("M "+type);
            }
        }
        public void onAccuracyChanged(Sensor sensor,int accuracy){}
        public void onSensorChanged(SensorEvent e){
            if(closed)return;
            float[] v=e.values;
            switch(e.sensor.getType()){
            case Sensor.TYPE_GYROSCOPE:
                gt=e.timestamp;System.arraycopy(v,0,gyro,0,3);break;
            case Sensor.TYPE_ROTATION_VECTOR:
                rt=e.timestamp;SensorManager.getQuaternionFromVector(q,v);break;
            case Sensor.TYPE_ACCELEROMETER:
                if(e.timestamp<=at)return;
                at=e.timestamp;
                send("I "+at+" "+v[0]+" "+v[1]+" "+v[2]+" "+gt+" "+gyro[0]+" "+gyro[1]+" "+gyro[2]+" "+rt+" "+q[1]+" "+q[2]+" "+q[3]+" "+q[0]);
                break;
            }
        }
    }

    private final class Board extends View {
        final Paint paint=new Paint(Paint.ANTI_ALIAS_FLAG|Paint.FILTER_BITMAP_FLAG);
        final RectF display=new RectF();
        final HashSet<Integer> down=new HashSet<>();
        final int white=0xfff4f8fc,muted=0xffa8c2d8,mint=0xff80dfce,card=0xff18354f,navy=0xff10273f;
        String status,mode;
        JSONObject state;
        Bitmap frame;
        float scale,ox,oy;
        int pressed=-1;
        Board(){super(Desk.this);reset();}
        void reset(){
            frame=null;mode="";status="请在电脑的 MyPhone 中选择功能并连接";state=new JSONObject();down.clear();invalidate();
        }
        void box(Canvas c,float x,float y,float w,float h,int color){
            paint.setColor(color);paint.setStyle(Paint.Style.FILL);c.drawRoundRect(x,y,x+w,y+h,14,14,paint);
        }
        void text(Canvas c,String value,float x,float y,float size,int color,boolean bold,float limit){
            paint.setColor(color);paint.setTypeface(bold?Typeface.DEFAULT_BOLD:Typeface.DEFAULT);paint.setTextSize(size);
            if(paint.measureText(value)>limit)value=value.substring(0,paint.breakText(value,true,limit-size,null))+"…";
            c.drawText(value,x,y,paint);
        }
        void metric(Canvas c,int i,String name,String value,double pct){
            float x=26+i*239;
            box(c,x,77,225,116,card);
            text(c,name,x+16,106,16,muted,false,195);
            text(c,value,x+16,151,30,white,true,198);
            box(c,x+16,171,193,6,0xff35506a);
            if(pct>0)box(c,x+16,171,(float)(193*Math.min(1,pct/100)),6,mint);
        }
        void line(Canvas c,int y,String title,String info,String detail,float offset){
            box(c,26,y,942,72,card);
            text(c,title,42,y+43,19,mint,true,132);
            text(c,info,185,y+29,20,white,true,746);
            text(c,detail,185,y+55,15,muted,false,746);
            if(offset>=0)box(c,185,y+64,Math.min(754,754*offset),3,mint);
        }
        @Override public void onDraw(Canvas c){
            c.drawColor(mode.equals("display")?Color.BLACK:navy);
            if(frame!=null){
                float ratio=Math.min(getWidth()/(float)frame.getWidth(),getHeight()/(float)frame.getHeight());
                float dx=(getWidth()-ratio*frame.getWidth())/2, dy=(getHeight()-ratio*frame.getHeight())/2;
                display.set(dx,dy,getWidth()-dx,getHeight()-dy);
                c.drawBitmap(frame,null,display,paint);
                return;
            }
            scale=Math.min(getWidth()/994f,getHeight()/460f);
            ox=(getWidth()-994*scale)/2;oy=(getHeight()-460*scale)/2;
            c.translate(ox,oy);c.scale(scale,scale);
            text(c,"MyPhone",26,48,30,white,true,156);
            text(c,mode.equals("imu")?"IMU  实验室":"科研与 AI 控制中心",188,46,21,mint,true,480);
            text(c,state.optString("clock","USB"),775,45,19,muted,true,195);
            if(mode.isEmpty()||mode.equals("display")){
                text(c,mode.isEmpty()?status:"正在准备 Windows 副屏…",38,235,26,white,true,900);return;
            }
            boolean imu=mode.equals("imu");
            JSONArray names=state.optJSONArray("names"),values=state.optJSONArray("values"),bars=state.optJSONArray("bars");
            if(names==null||values==null||bars==null)return;
            for(int i=0;i<4;i++)metric(c,i,names.optString(i),values.optString(i),bars.optDouble(i,0));
            line(c,208,imu?"加速度":"科研任务",state.optString("task"),state.optString("detail"),(float)state.optDouble("progress",-1));
            line(c,291,imu?"角速度":"AI 会话",state.optString("agent"),state.optString("extra"),-1);
            JSONArray buttons=state.optJSONArray("buttons");
            if(buttons!=null)for(int i=0;i<4;i++){
                int x=26+i*239;
                box(c,x,382,225,60,pressed==i?0xff529fa6:i==0?mint:0xff254b6c);
                text(c,buttons.optString(i),x+20,420,20,i==0?navy:white,true,190);
            }
        }
        @Override public boolean onTouchEvent(MotionEvent e){
            if(link==null||link.closed)return true;
            int action=e.getActionMasked();
            if(frame==null){
                int index=(int)Math.floor(((e.getX()-ox)/scale-26)/239);
                float y=(e.getY()-oy)/scale;
                if(y<382||y>442||index<0||index>3)index=-1;
                if(action==MotionEvent.ACTION_DOWN)pressed=index;
                if(action==MotionEvent.ACTION_UP){
                    if(pressed==index && index>=0){link.send("A "+index);performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY);}
                    pressed=-1;
                }
                if(action==MotionEvent.ACTION_CANCEL)pressed=-1;
                invalidate();return true;
            }
            for(int i=0;i<e.getPointerCount();i++){
                if(action!=MotionEvent.ACTION_MOVE && action!=MotionEvent.ACTION_CANCEL && i!=e.getActionIndex())continue;
                int id=e.getPointerId(i);
                int op=action==MotionEvent.ACTION_MOVE?1:(action==MotionEvent.ACTION_DOWN||action==MotionEvent.ACTION_POINTER_DOWN?0:2);
                if(op==0 && display.contains(e.getX(i),e.getY(i)))down.add(id);
                if(!down.contains(id))continue;
                int x=Math.round((e.getX(i)-display.left)*10000/display.width());
                int y=Math.round((e.getY(i)-display.top)*10000/display.height());
                link.send("T "+id+" "+op+" "+Math.max(0,Math.min(10000,x))+" "+Math.max(0,Math.min(10000,y)));
                if(op==2)down.remove(id);
            }
            return true;
        }
    }
}
