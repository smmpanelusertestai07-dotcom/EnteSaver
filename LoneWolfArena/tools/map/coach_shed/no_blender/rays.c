// what bake_shade.py finds in Blender, as a small program of its own: near, day, hid for each place (same fan of 44 rays, same sums)
#include <stdio.h>
#include <stdlib.h>
#include <math.h>
#include <float.h>
#define RAYS 44
#define REACH 1.5
#define FAR_ 60.0
typedef struct { float lo[3], hi[3]; int a, n; } Node;      // n > 0: a leaf of n faces from a; else children a and a+1
static float *V; static int *F, *order; static unsigned char *G; static int nf, nn; static Node *T; static float *mid;
static void bounds(Node *b, int from, int n) { for (int k = 0; k < 3; k++) { b->lo[k] = FLT_MAX; b->hi[k] = -FLT_MAX; }
    for (int i = from; i < from + n; i++) for (int c = 0; c < 3; c++) { float *p = V + 3 * F[3 * order[i] + c]; for (int k = 0; k < 3; k++) { if (p[k] < b->lo[k]) b->lo[k] = p[k]; if (p[k] > b->hi[k]) b->hi[k] = p[k]; } } }
static int axis; static int cmp(const void *a, const void *b) { float x = mid[3 * *(int *)a + axis], y = mid[3 * *(int *)b + axis]; return (x > y) - (x < y); }
static void split(int at, int from, int n) { Node *b = T + at; bounds(b, from, n); if (n <= 4) { b->a = from; b->n = n; return; }
    float lo[3] = {FLT_MAX, FLT_MAX, FLT_MAX}, hi[3] = {-FLT_MAX, -FLT_MAX, -FLT_MAX}; for (int i = from; i < from + n; i++) for (int k = 0; k < 3; k++) { float m = mid[3 * order[i] + k]; if (m < lo[k]) lo[k] = m; if (m > hi[k]) hi[k] = m; }
    axis = 0; for (int k = 1; k < 3; k++) if (hi[k] - lo[k] > hi[axis] - lo[axis]) axis = k; qsort(order + from, n, sizeof(int), cmp);
    int c = nn; nn += 2; b->a = c; b->n = 0; split(c, from, n / 2); split(c + 1, from + n / 2, n - n / 2); }
static int cast(const double *o, const double *d, double *dist, double *nd) { double best = FAR_; int hit = -1, stack[128], sp = 0; stack[sp++] = 0; double inv[3]; for (int k = 0; k < 3; k++) inv[k] = 1.0 / (fabs(d[k]) < 1e-12 ? (d[k] < 0 ? -1e-12 : 1e-12) : d[k]);
    while (sp) { Node *b = T + stack[--sp]; double t0 = 0, t1 = best; for (int k = 0; k < 3; k++) { double a = (b->lo[k] - 1e-6 - o[k]) * inv[k], c = (b->hi[k] + 1e-6 - o[k]) * inv[k]; if (a > c) { double q = a; a = c; c = q; } if (a > t0) t0 = a; if (c < t1) t1 = c; } if (t0 > t1) continue;
        if (!b->n) { stack[sp++] = b->a; stack[sp++] = b->a + 1; continue; }
        for (int i = b->a; i < b->a + b->n; i++) { int f = order[i]; float *A = V + 3 * F[3 * f], *B = V + 3 * F[3 * f + 1], *C = V + 3 * F[3 * f + 2]; double e1[3], e2[3], s[3]; for (int k = 0; k < 3; k++) { e1[k] = B[k] - A[k]; e2[k] = C[k] - A[k]; s[k] = o[k] - A[k]; }
            double n[3] = {e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0]}, det = -(n[0] * d[0] + n[1] * d[1] + n[2] * d[2]); if (fabs(det) < 1e-14) continue;
            double t = (n[0] * s[0] + n[1] * s[1] + n[2] * s[2]) / det; if (t < 0 || t >= best) continue;
            double q[3] = {s[1] * d[2] - s[2] * d[1], s[2] * d[0] - s[0] * d[2], s[0] * d[1] - s[1] * d[0]}; double u = (e2[0] * q[0] + e2[1] * q[1] + e2[2] * q[2]) / -det * -1, v = -(e1[0] * q[0] + e1[1] * q[1] + e1[2] * q[2]) / det;
            // (Moeller-Trumbore with the ray turned round: u from e2 . (s x d), v from -e1 . (s x d))
            u = (e2[0] * q[0] + e2[1] * q[1] + e2[2] * q[2]) / det; if (u < 0 || v < 0 || u + v > 1) continue; best = t; hit = f; *nd = -det; } }
    *dist = best; return hit; }
int main(int c, char **a) { FILE *f = fopen(a[1], "rb"); int nv, np; if (fread(&nv, 4, 1, f) != 1 || fread(&nf, 4, 1, f) != 1 || fread(&np, 4, 1, f) != 1) return 1;
    V = malloc(12L * nv); F = malloc(12L * nf); G = malloc(nf); float *P = malloc(12L * np), *N = malloc(12L * np); size_t r = fread(V, 12, nv, f) + fread(F, 12, nf, f) + fread(G, 1, nf, f) + fread(P, 12, np, f) + fread(N, 12, np, f); fclose(f); if (r != (size_t)nv + 2L * nf + 2L * np) return 2;
    order = malloc(4L * nf); mid = malloc(12L * nf); T = malloc(sizeof(Node) * (2L * nf + 2)); for (int i = 0; i < nf; i++) { order[i] = i; for (int k = 0; k < 3; k++) mid[3 * i + k] = (V[3 * F[3 * i] + k] + V[3 * F[3 * i + 1] + k] + V[3 * F[3 * i + 2] + k]) / 3; } nn = 1; split(0, 0, nf);
    double fan[RAYS][3]; for (int i = 0; i < RAYS; i++) { double k = (i + .5) / RAYS, q = sqrt(k), t = i * M_PI * (3 - sqrt(5)); fan[i][0] = q * cos(t); fan[i][1] = q * sin(t); fan[i][2] = sqrt(1 - k); }
    double *out = calloc(3L * np, 8);
    for (int i = 0; i < np; i++) { double n[3] = {N[3 * i], N[3 * i + 1], N[3 * i + 2]}, o[3] = {P[3 * i], P[3 * i + 1], P[3 * i + 2]}, up[3] = {0, 0, 0}, A[3], B[3]; if (fabs(n[1]) < .9) up[1] = 1; else up[0] = 1;
        A[0] = up[1] * n[2] - up[2] * n[1]; A[1] = up[2] * n[0] - up[0] * n[2]; A[2] = up[0] * n[1] - up[1] * n[0]; double l = sqrt(A[0] * A[0] + A[1] * A[1] + A[2] * A[2]); if (l < 1e-9) l = 1e-9; for (int k = 0; k < 3; k++) A[k] /= l;
        B[0] = n[1] * A[2] - n[2] * A[1]; B[1] = n[2] * A[0] - n[0] * A[2]; B[2] = n[0] * A[1] - n[1] * A[0]; double s = 0, b = 0, h = 0;
        for (int j = 0; j < RAYS; j++) { double d[3], dist, nd = 0; for (int k = 0; k < 3; k++) d[k] = fan[j][0] * A[k] + fan[j][1] * B[k] + fan[j][2] * n[k]; l = sqrt(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]); for (int k = 0; k < 3; k++) d[k] /= l; int hit = cast(o, d, &dist, &nd);
            if (hit < 0) b++; else { if (dist < REACH) s += pow(1 - dist / REACH, .8); if (G[hit]) b++; if (dist < REACH && nd > 0) h++; } }
        out[i] = s / RAYS; out[np + i] = b / RAYS; out[2L * np + i] = h / RAYS; }
    f = fopen(a[2], "wb"); fwrite(out, 8, 3L * np, f); fclose(f); printf("SHADED %d places, %d faces\n", np, nf); return 0; }
