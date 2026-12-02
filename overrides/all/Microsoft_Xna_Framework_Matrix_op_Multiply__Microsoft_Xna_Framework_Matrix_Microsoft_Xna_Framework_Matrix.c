/* mgrt override
 * function:  Microsoft_Xna_Framework_Matrix_op_Multiply__Microsoft_Xna_Framework_Matrix_Microsoft_Xna_Framework_Matrix
 * generated: c93e3c5f965222bd
 * from:      Skinned3D/Microsoft/Xna/Framework/Matrix.c
 *
 * Hand-written in place of what IL2C generated (docs/c-overrides.md). The generated
 * version is Microsoft_Xna_Framework_Matrix_op_Multiply__Microsoft_Xna_Framework_Matrix_Microsoft_Xna_Framework_Matrix__mgrt_generated (callable here); its text at the time of
 * writing is in Microsoft_Xna_Framework_Matrix_op_Multiply__Microsoft_Xna_Framework_Matrix_Microsoft_Xna_Framework_Matrix.generated.c. Compiled for every platform: guard platform code
 * with #ifdef _arch_dreamcast, use sh4zam for math. */

/* Matrix * Matrix with sh4zam's shz_mat4x4_mult (XMTRX and FTRV on the Dreamcast, its portable C
 * back-end elsewhere). XNA's matrices are rows; read as sh4zam's column-major matrices they are
 * the transposes, and (A * B)^T = B^T * A^T, so B goes on the left. FTRV is an approximation:
 * the last bits may differ from the generated code (sh4zam's AGENTS.md: not a reason to keep it).
 * shz_mat4x4_mult clobbers XMTRX, which the core loads again at every 3D draw. */
#include <sh4zam/shz_sh4zam.h>

Microsoft_Xna_Framework_Matrix Microsoft_Xna_Framework_Matrix_op_Multiply__Microsoft_Xna_Framework_Matrix_Microsoft_Xna_Framework_Matrix(Microsoft_Xna_Framework_Matrix matrix1, Microsoft_Xna_Framework_Matrix matrix2)
{
    shz_mat4x4_t                   lhs, out;   /* 8-byte aligned, as shz_mat4x4_mult wants */
    Microsoft_Xna_Framework_Matrix result;
    memcpy(lhs.elem, &matrix2, sizeof(lhs.elem));
    shz_mat4x4_mult_unaligned(&out, &lhs, (const float *)&matrix1);
    memcpy(&result, out.elem, sizeof(out.elem));
    return result;
}
