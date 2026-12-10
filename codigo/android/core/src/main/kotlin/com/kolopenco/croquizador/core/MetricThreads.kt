package com.kolopenco.croquizador.core

/** Same ISO 262 / DIN 13 selections as Windows 1.8.19 (Bossard / VÖLKEL tables). */
object MetricThreads {
    data class Row(val normal:Double?,val fine:List<Double>)
    private fun row(normal:Double?,vararg fine:Double)=Row(normal,fine.toList())
    val table=mapOf(1.2 to row(.25),1.4 to row(.3),1.6 to row(.35),1.8 to row(.35),2.0 to row(.4),2.5 to row(.45,.35),3.0 to row(.5,.35),3.5 to row(.6,.35),4.0 to row(.7,.5,.35),5.0 to row(.8,.5),6.0 to row(1.0,.75,.5),7.0 to row(1.0,.75,.5),8.0 to row(1.25,1.0,.75,.5),10.0 to row(1.5,1.25,1.0,.75,.5),12.0 to row(1.75,1.25,1.5,1.0,.75,.5),14.0 to row(2.0,1.5,1.25,1.0,.75,.5),16.0 to row(2.0,1.5,1.25,1.0,.75,.5),18.0 to row(2.5,1.5,2.0,1.25,1.0,.75,.5),20.0 to row(2.5,1.5,2.0,1.25,1.0,.75,.5),22.0 to row(2.5,1.5,2.0,1.25,1.0,.75,.5),24.0 to row(3.0,2.0,1.5,1.25,1.0,.75,.5),25.0 to row(null,1.5,1.0),27.0 to row(3.0,2.0,1.5,1.0),30.0 to row(3.5,2.0,3.0,2.5,1.5,1.0),33.0 to row(3.5,2.0,3.0,1.5),35.0 to row(null,2.0,1.5,1.0),36.0 to row(4.0,3.0,2.0,1.5,1.0),39.0 to row(4.0,3.0,2.0,1.5),40.0 to row(null,3.0,2.0,1.5,1.0),42.0 to row(4.5),45.0 to row(4.5),48.0 to row(5.0))
    fun nominal(text:String)=text.trim().trimStart('M','m','Ø','ø').replace(',','.').toDoubleOrNull() ?: 0.0
    fun pitch(diameter:Double,kind:String)=if(kind=="Paso fino")table[diameter]?.fine?.firstOrNull() else table[diameter]?.normal
    fun valid(d:Double,p:Double,kind:String)=p.isFinite()&&p>0&&p<d/2&&(kind=="Paso especial"||kind=="Paso normal"&&table[d]?.normal?.let{kotlin.math.abs(it-p)<1e-8}==true||kind=="Paso fino"&&table[d]?.fine?.any{kotlin.math.abs(it-p)<1e-8}==true)
}
