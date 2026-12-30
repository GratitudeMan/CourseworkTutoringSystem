import { request } from '@/utils/request'



export interface StudentProfile {

  id: number

  nickName: string

  grade: number

  currentGradeFocus: number

  /** 1=上学期 2=下学期 */

  semester?: number

}



export function getStudentMe() {

  return request<StudentProfile>({ url: '/students/me' })

}



export function updateStudentMe(nickName: string, grade: number, semester: number) {

  return request<StudentProfile>({

    url: '/students/me',

    method: 'PUT',

    data: { nickName, grade, semester },

  })

}


