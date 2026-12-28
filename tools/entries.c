// Helper for tools/packages.py. Inflates a raw deflate stream and prints, for every block:
// <bit position> <output position> <earlier bytes that later data refers to> <of those, not zero>
// Usage: entries <file> <offset> <length>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <stdint.h>
#define W 32768
static uint8_t*in;static size_t ip,il;static uint64_t bb;static int bc;
static inline void need(int n){while(bc<n){bb|=(uint64_t)(ip<il?in[ip]:0)<<bc;ip++;bc+=8;}}
static inline unsigned bits(int n){if(!n)return 0;need(n);unsigned v=bb&((1u<<n)-1);bb>>=n;bc-=n;return v;}
typedef struct{uint16_t t[1<<15];uint8_t l[1<<15];}H;
static void mk(H*h,uint8_t*len,int n){int c[16]={0},nx[16],code=0;for(int i=0;i<n;i++)c[len[i]]++;c[0]=0;for(int b=1;b<16;b++){code=(code+c[b-1])<<1;nx[b]=code;}memset(h->l,0,sizeof h->l);
 for(int s=0;s<n;s++){int L=len[s];if(!L)continue;int c0=nx[L]++,r=0;for(int i=0;i<L;i++)r|=((c0>>i)&1)<<(L-1-i);for(int k=r;k<1<<15;k+=1<<L){h->t[k]=s;h->l[k]=L;}}}
static inline int sym(H*h){need(15);int k=bb&32767;int L=h->l[k];if(!L){fprintf(stderr,"bad code\n");exit(1);}bb>>=L;bc-=L;return h->t[k];}
typedef struct{uint64_t bit,out;int n,nz;uint8_t map[W];}B;
static B ring[64];static int nb=0,first=0;
static uint8_t hist[W];static uint64_t op;
static void flush1(){B*b=&ring[first%64];printf("%llu %llu %d %d\n",(unsigned long long)b->bit,(unsigned long long)b->out,b->n,b->nz);first++;}
static inline void put(uint8_t c){hist[op++&(W-1)]=c;}
static inline void copy(int len,int d){
 uint64_t s=op-d;
 for(int j=nb-1;j>=first;j--){B*b=&ring[j%64];if(s>=b->out)break;uint64_t e=s+len;if(e>b->out)e=b->out;for(uint64_t q=s;q<e;q++){int r=b->out-1-q;if(r>=0&&r<W&&!b->map[r]){b->map[r]=1;b->n++;if(hist[q&(W-1)])b->nz++;}}}
 for(int i=0;i<len;i++)put(hist[(op-d)&(W-1)]);}
int main(int c,char**v){FILE*f=fopen(v[1],"rb");long off=atol(v[2]);il=atol(v[3]);in=malloc(il+8);fseek(f,off,0);if(fread(in,1,il,f)!=il)return 1;
 static const short lb[]={3,4,5,6,7,8,9,10,11,13,15,17,19,23,27,31,35,43,51,59,67,83,99,115,131,163,195,227,258},le[]={0,0,0,0,0,0,0,0,1,1,1,1,2,2,2,2,3,3,3,3,4,4,4,4,5,5,5,5,0},db[]={1,2,3,4,5,7,9,13,17,25,33,49,65,97,129,193,257,385,513,769,1025,1537,2049,3073,4097,6145,8193,12289,16385,24577},de[]={0,0,0,0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,8,8,9,9,10,10,11,11,12,12,13,13};
 static H L,D,C;int last=0;
 while(!last){uint64_t bit=(uint64_t)ip*8-bc;while(first<nb&&(nb-first==64||op-ring[first%64].out>=W))flush1();
  B*b=&ring[nb++%64];memset(b,0,sizeof*b);b->bit=bit;b->out=op;
  last=bits(1);int ty=bits(2);
  if(ty==0){bits(bc&7);int n=bits(16);bits(16);while(n--)put(bits(8));continue;}
  uint8_t len[320]={0};int nl=288,nd=30;
  if(ty==1){for(int i=0;i<288;i++)len[i]=i<144?8:i<256?9:i<280?7:8;mk(&L,len,288);for(int i=0;i<30;i++)len[i]=5;mk(&D,len,30);}
  else{nl=bits(5)+257;nd=bits(5)+1;int nc=bits(4)+4;static const uint8_t o[]={16,17,18,0,8,7,9,6,10,5,11,4,12,3,13,2,14,1,15};uint8_t cl[19]={0};for(int i=0;i<nc;i++)cl[o[i]]=bits(3);mk(&C,cl,19);
   int i=0;while(i<nl+nd){int s=sym(&C);if(s<16)len[i++]=s;else{int p=0,r;if(s==16){p=len[i-1];r=3+bits(2);}else if(s==17)r=3+bits(3);else r=11+bits(7);while(r--)len[i++]=p;}}
   uint8_t dl[32]={0};memcpy(dl,len+nl,nd);len[nl]=0;mk(&L,len,nl);mk(&D,dl,nd);}
  for(;;){int s=sym(&L);if(s<256)put(s);else if(s==256)break;else{s-=257;int n=lb[s]+bits(le[s]);int d=sym(&D);d=db[d]+bits(de[d]);copy(n,d);}}
 }
 while(first<nb)flush1();fprintf(stderr,"out %llu\n",(unsigned long long)op);}
